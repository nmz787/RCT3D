using System.Numerics;
using RCT3D.Interop.Models;
using System;
using System.Collections.Generic;

namespace RCT3D.Render.Rides.Tracks;

internal sealed class TrackMeshGeometry
{
    private readonly List<TrackVertex> _vertices = new();
    private readonly List<uint> _indices = new();
    private readonly List<RenderRegionIndexRange> _regions = new();
    private RenderRegionCoordinate? _region;
    private List<TrackCenterlinePath>? _centerlineCapture;
    private float _verticalOffset;
    private Vector3 _profileOffset;
    private TrackCenterlineFrame[]? _referenceFrames;
    private float _trackBankAngleDegrees = 22.5f;
    private int _firstVertex;
    private int _firstIndex;

    public void SetVerticalOffset(float offset) => _verticalOffset = offset;

    public void SetProfileOffset(Vector3 offset) => _profileOffset = offset;

    public void SetTrackBankAngleDegrees(float angle) => _trackBankAngleDegrees = angle;

    public float TrackBankAngleDegrees => _trackBankAngleDegrees;

    public float VerticalOffset => _verticalOffset;

    public float CenterlineVerticalOffset { get; set; }

    public void SetReferenceFrames(TrackCenterlineFrame[]? frames) => _referenceFrames = frames;

    public TrackCenterlineFrame[] GetFrames(
        ReadOnlySpan<Vector3> centerline, float rollBegin, float rollEnd,
        Vector3? startTangent, Vector3? endTangent, Vector3? preferredSide, bool smoothRollTransition) =>
        _referenceFrames ?? TrackMeshPartGenerator.CreateFrames(
            centerline, rollBegin, rollEnd, startTangent, endTangent, preferredSide, smoothRollTransition);

    public void BeginCenterlineCapture()
    {
        if (_centerlineCapture != null)
        {
            throw new InvalidOperationException("Track centerline capture is already active.");
        }

        _centerlineCapture = new List<TrackCenterlinePath>();
        _centerlineCaptureStarts = new List<(int, int)>();
    }

    public TrackCenterlinePath[] EndCenterlineCapture()
    {
        return EndCenterlineCapture(out _);
    }

    public void CaptureCenterline(in RCTTrackElementData track, ReadOnlySpan<Vector3> centerline, float rollBegin, float rollEnd, Vector3? startTangent, Vector3? endTangent, Vector3? preferredSide, bool smoothRollTransition)
    {
        if (_centerlineCapture != null)
        {
            // Mark the first vertex and index emitted for this centerline.
            _centerlineCaptureStarts!.Add((_vertices.Count, _indices.Count));
            Vector3[] array = centerline.ToArray();
            for (int i = 0; i < array.Length; i++)
            {
                array[i].Y += _verticalOffset;
                array[i] += _profileOffset;
            }

            TrackCenterlineFrame[] frames = GetFrames(centerline, rollBegin, rollEnd, startTangent, endTangent, preferredSide, smoothRollTransition);
            _centerlineCapture.Add(new TrackCenterlinePath(track.Sequence, array, frames));
        }
    }

    public void BeginRegion(RenderRegionCoordinate region)
    {
        if (_region.HasValue)
            throw new InvalidOperationException("A track mesh region is already open.");

        _region = region;
        _firstVertex = _vertices.Count;
        _firstIndex = _indices.Count;
    }

    public void EndRegion()
    {
        if (!_region.HasValue)
            throw new InvalidOperationException("No track mesh region is open.");

        if (_indices.Count > _firstIndex) {
            var range = RenderRegionMeshRanges.Create(_region.Value, _vertices, _indices, _firstVertex, _firstIndex);
            _regions.Add(range);
        }

        _region = null;
    }

    public TrackMeshData Build() => new(_vertices.ToArray(), _indices.ToArray(), _regions.ToArray());

    public uint AddIndexedVertex(Vector3 position, Vector3 normal, TrackRgba8 color, TrackRailSpecularData specular)
    {
        var index = (uint)_vertices.Count;
        position.Y += _verticalOffset;
        position += _profileOffset;
        _vertices.Add(new TrackVertex(position, Vector3.Normalize(normal), color, specular.Roughness, specular.Metalness));
        return index;
    }

    public void AddIndexedTriangle(uint a, uint b, uint c)
    {
        var positionA = _vertices[checked((int)a)].Position;
        var positionB = _vertices[checked((int)b)].Position;
        var positionC = _vertices[checked((int)c)].Position;
        var cross = Vector3.Cross(positionB - positionA, positionC - positionA);
        if (cross.LengthSquared() <= float.Epsilon) return;

        _indices.Add(a);
        _indices.Add(b);
        _indices.Add(c);
    }

    internal readonly record struct CapturedGeometryRange(int FirstVertex, int VertexCount, int FirstIndex, int IndexCount);

    private List<(int Vertex, int Index)>? _centerlineCaptureStarts;

    // Pair each path with its mesh range for selective rollback.
    public TrackCenterlinePath[] EndCenterlineCapture(out CapturedGeometryRange[] ranges)
    {
        if (_centerlineCapture == null)
        {
            throw new InvalidOperationException("Track centerline capture is not active.");
        }

        TrackCenterlinePath[] result = _centerlineCapture.ToArray();
        ranges = new CapturedGeometryRange[result.Length];
        for (int i = 0; i < ranges.Length; i++)
        {
            var start = _centerlineCaptureStarts![i];
            var end = i + 1 < ranges.Length ? _centerlineCaptureStarts[i + 1] : (_vertices.Count, _indices.Count);
            ranges[i] = new CapturedGeometryRange(start.Vertex, end.Item1 - start.Vertex, start.Index, end.Item2 - start.Index);
        }

        _centerlineCapture = null;
        _centerlineCaptureStarts = null;
        return result;
    }

    // Remove a fragment from the active region and rebase later vertex references.
    public void DiscardCapturedGeometry(CapturedGeometryRange range)
    {
        if (range.FirstVertex < _firstVertex || range.FirstIndex < _firstIndex || range.FirstVertex + range.VertexCount > _vertices.Count || range.FirstIndex + range.IndexCount > _indices.Count)
        {
            throw new InvalidOperationException("Captured track geometry range is outside the active region.");
        }

        if (range.VertexCount == 0 && range.IndexCount == 0)
            return;
        int endVertex = range.FirstVertex + range.VertexCount;
        int endIndex = range.FirstIndex + range.IndexCount;
        // Later geometry must own its vertices before the captured range can be removed.
        for (int i = endIndex; i < _indices.Count; i++)
        {
            if (_indices[i] >= range.FirstVertex && _indices[i] < endVertex)
                throw new InvalidOperationException("Track centerlines share vertices across captured geometry ranges.");
        }

        _vertices.RemoveRange(range.FirstVertex, range.VertexCount);
        _indices.RemoveRange(range.FirstIndex, range.IndexCount);
        for (int i = range.FirstIndex; i < _indices.Count; i++)
            if (_indices[i] >= endVertex)
                _indices[i] -= (uint)range.VertexCount;
    }
}
