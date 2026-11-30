using System;
using System.IO;
using System.Linq;
using System.Numerics;
using RCT3D.Interop.Models;
using RCT3D.Render;
using RCT3D.Render.Rides;
using RCT3D.Render.Rides.Entrances;
using RCT3D.Render.Rides.Supports;
using RCT3D.Render.Rides.Tracks;

internal static class GeometryProbe
{
    // Emit independently identifiable triangles so the rollback can be checked on both sides of a removed range.
    private sealed class MarkerGeometry : ITrackPartGenerator
    {
        public void Add(in RCTTrackElementData track, TrackMeshGeometry geometry, ReadOnlySpan<Vector3> centerline,
            ReadOnlySpan<RCTPaletteEntry> palette, float rollBegin,float rollEnd,Vector3? startTangent,Vector3? endTangent,Vector3? preferredSide,bool smoothRollTransition)
        {
            bool hasLength=false;
            for(int i=1;i<centerline.Length;i++)hasLength|=Vector3.DistanceSquared(centerline[i-1],centerline[i])>float.Epsilon;
            Vector3 p=centerline[0];
            uint a=geometry.AddIndexedVertex(hasLength?p:new Vector3(float.NaN,0,0),Vector3.UnitY,default,default);
            uint b=geometry.AddIndexedVertex(p+Vector3.UnitX,Vector3.UnitY,default,default);
            uint c=geometry.AddIndexedVertex(p+Vector3.UnitZ,Vector3.UnitY,default,default);
            geometry.AddIndexedTriangle(a,b,c);
        }
    }
    private static readonly ITrackPartGenerator[] generators={new MarkerGeometry()};
    public static int Main(string[] args)
    {
        if (args.Length > 0 && (args[0] == "--save-controls" || args[0] == "--load-controls" || args[0] == "--legacy-controls")) return ControlsProbe.Run(args[0]);
        if (args.Length > 0 && args[0] == "--keyboard-controls") return KeyboardControlsProbe.Run();
        if (args.Length > 0 && args[0] == "--mouse-look") return MouseLookProbe.Run();
        if (args.Length > 0 && args[0] == "--native-rides") return RideProbe.Run();
        if (args.Length > 0 && args[0] == "--native-movement") return MovementProbe.CheckNative();
        MovementProbe.CheckNavigation();
        var single = new RCTTrackElementData {
            Part=RCTTrackElementType.DiagFlat, RideType=RCTRideType.SpiralRollerCoaster,
            TileX=5, TileY=5, BaseHeight=10, ClearanceHeight=12,
            SequenceCount=4, RotationBegin=4, RotationEnd=4,
        };
        (int X,int Y)[] offsets={(0,0),(-1,0),(0,1),(-1,1)};
        var complete = new RCTTrackElementData[4];
        for(int i=0;i<4;i++) {
            complete[i]=single;complete[i].Sequence=(byte)i;
            complete[i].SequenceOffsetX=(sbyte)offsets[i].X;complete[i].SequenceOffsetY=(sbyte)offsets[i].Y;
            complete[i].TileX+=offsets[i].X;complete[i].TileY+=offsets[i].Y;
        }
        var partial=single;partial.TileX=10;partial.TileY=10;
        var elements=complete.Concat(new[]{partial}).ToArray();
        var config=new TrackRideConfiguration(single.RideType,generators,RideSupportStyle.None,0,0,0,null,true,null,22.5f);
        var surfaces=new RCTTileSurfaceData[16*16];
        var result=new TrackMeshBuilder(new[]{config}).Build(elements,Array.Empty<RCTTilePathData>(),Array.Empty<RCTRideEntranceData>(),
            surfaces,new MapOccupancyMap(surfaces,16,16),16,16,new RCTPaletteEntry[256]);
        if(result.TrackElements.Length!=5||result.Centerlines.Length!=1||result.Tracks.Vertices.Length!=3||result.Tracks.Indices.Length!=3)
            throw new Exception("Partial zero-length fragment was published or valid complete geometry was lost");
        Validate(result.Tracks);
        Console.WriteLine("PASS: complete diagonal retained; zero-length decorative fragment omitted; its injected NaN vertices/indices rolled back; raw occupancy records retained");
        var malformed=single;malformed.SequenceCount=1;
        try {
            new TrackMeshBuilder(new[]{config}).Build(new[]{malformed},Array.Empty<RCTTilePathData>(),Array.Empty<RCTRideEntranceData>(),
                surfaces,new MapOccupancyMap(surfaces,16,16),16,16,new RCTPaletteEntry[256]);
            throw new Exception("Complete malformed piece was incorrectly tolerated");
        } catch(InvalidDataException e) when(e.Message.StartsWith("Complete track piece")) {}
        Console.WriteLine("PASS: complete zero-length piece still fails strictly");
        var bad=new TrackCenterlinePath(0,new[]{Vector3.Zero,new Vector3(float.NaN,0,0)},Array.Empty<TrackCenterlineFrame>());
        if(TrackMeshBuilder.HasUsableCenterline(bad,out _))throw new Exception("Non-finite path was accepted");
        var geometry=new TrackMeshGeometry();geometry.BeginRegion(new RenderRegionCoordinate(0,0));geometry.BeginCenterlineCapture();
        Vector3[] valid={Vector3.Zero,Vector3.UnitX},zero={Vector3.Zero,Vector3.Zero};
        for(int i=0;i<3;i++) {
            var record=single;record.Sequence=(byte)i;
            TrackCenterlineGeometry.AddParts(record,geometry,i==1?zero:valid,generators,Array.Empty<RCTPaletteEntry>());
        }
        var paths=geometry.EndCenterlineCapture(out var ranges);
        if(paths.Length!=3||TrackMeshBuilder.HasUsableCenterline(paths[1],out _))throw new Exception("Fixture did not create invalid middle capture");
        geometry.DiscardCapturedGeometry(ranges[1]);geometry.EndRegion();var mesh=geometry.Build();Validate(mesh);
        if(mesh.Vertices.Length!=6||mesh.Indices.Length!=6||mesh.Indices.Max()!=5)throw new Exception("Discarding an invalid capture lost valid neighbors or failed to remap indices");
        Console.WriteLine("PASS: non-finite path rejected; invalid middle capture removed while both valid neighboring meshes survive with correct indices");
        CheckTerrainNavigation();
        CheckEntranceMarkers();
        return 0;
    }
    // Check landing, slope sampling, and collision at path and entrance boundaries.
    private static void CheckTerrainNavigation()
    {
        const float eyeHeight = 1.55f;
        var terrain = Enumerable.Repeat(new RCTTileSurfaceData { BaseZ = 8 }, 6).ToArray();
        var paths = new[] {
            new RCTTilePathData { TileX = 1, TileY = 0, BaseZ = 8 },
            new RCTTilePathData { TileX = 1, TileY = 1, BaseZ = 12 },
        };
        var navigation = new PathNavigation(paths, terrain, 3, 2);
        var overhead = new Vector3(1.5f, 100f, 1.5f);
        if (navigation.TrySnapToNearestPath(overhead, 4.5f, eyeHeight, out _)
            || !navigation.TryPlaceOnTerrainBelow(overhead, eyeHeight, out var ground)
            || ground.NodeIndex != -1 || Vector3.Distance(ground.Position, new(1.5f, 7.55f, 1.5f)) > 0.001f)
            throw new Exception("High camera did not land directly on terrain at eye height");
        foreach (var invalid in new[] { new Vector3(-1, 100, 1), new Vector3(9, 100, 1),
            new Vector3(1, 5, 1), new Vector3(float.NaN, 100, 1) })
            if (navigation.TryPlaceOnTerrainBelow(invalid, eyeHeight, out _))
                throw new Exception("Terrain placement accepted an outside, underground, or non-finite camera");
        if (!navigation.TryMove(ground, new(3, 0), eyeHeight, out var onPath) || onPath.NodeIndex != 0)
            throw new Exception("Terrain walking did not connect to a level path");
        if (!navigation.TryMove(onPath, new(3, 0), eyeHeight, out var offPath) || offPath.NodeIndex != -1)
            throw new Exception("Could not leave a ground-level path for terrain");
        if (!navigation.TrySnapToNearestPath(new(4.5f, 10.55f, 4.5f), 0.1f, eyeHeight, out var elevated)
            || !navigation.TryMove(elevated, new(3, 0), eyeHeight, out var atEdge)
            || atEdge.NodeIndex != 1 || atEdge.Position.X >= 6f)
            throw new Exception("Walking off a raised path dropped the guest to the terrain");
        navigation.TryPlaceOnTerrainBelow(new(1.5f, 100, 4.5f), eyeHeight, out var underBridge);
        navigation.TryMove(underBridge, new(3, 0), eyeHeight, out var belowBridge);
        if (belowBridge.NodeIndex != -1 || MathF.Abs(belowBridge.Position.Y - 7.55f) > 0.001f)
            throw new Exception("Terrain walking jumped onto an elevated path");
        terrain[0].NorthCornerHeight = terrain[0].EastCornerHeight = 1;
        var sloped = new PathNavigation(Array.Empty<RCTTilePathData>(), terrain, 3, 2);
        if (!sloped.TryPlaceOnTerrainBelow(overhead, eyeHeight, out var onSlope)
            || MathF.Abs(onSlope.Position.Y - 8.3f) > 0.001f)
            throw new Exception("Terrain placement ignored the rendered slope height");
        sloped.TryMove(onSlope, new(0.75f, 0), eyeHeight, out var uphill);
        if (MathF.Abs(uphill.Position.Y - 8.675f) > 0.001f)
            throw new Exception("Terrain walking did not follow the rendered slope");
        sloped.TryMove(offPath, new(20, 0), eyeHeight, out var border);
        if (border.Position.X >= 9f) throw new Exception("Terrain walking escaped the map boundary");
        Console.WriteLine("PASS: overhead terrain placement, slopes, map bounds, level path transitions, and elevated path separation");
    }
    private static void CheckEntranceMarkers()
    {
        var entrances = new[] {
            new RCTRideEntranceData { TileX = 1, TileY = 1, BaseHeight = 8, ClearanceHeight = 16, EntranceType = RCTRideEntranceType.Entrance },
            new RCTRideEntranceData { TileX = 2, TileY = 1, BaseHeight = 8, ClearanceHeight = 16, EntranceType = RCTRideEntranceType.Exit },
        };
        var shops = new[] {
            new RCTTrackElementData { TileX = 3, TileY = 1, BaseHeight = 4, ClearanceHeight = 12, IsShopOrFacility = 1 },
        };
        var mesh = new RideEntranceExitMeshBuilder(8, 8).Build(entrances, shops);
        foreach (var (color, bottom, top) in new[] {
            (new TrackRgba8(0, 255, 0, 255), 6f, 12f),
            (new TrackRgba8(255, 0, 0, 255), 6f, 12f),
            (new TrackRgba8(0, 0, 255, 255), 3f, 9f),
        }) {
            var vertices = mesh.Vertices.Where(vertex => vertex.Color == color).ToArray();
            if (vertices.Length == 0 || MathF.Abs(vertices.Min(vertex => vertex.Position.Y) - bottom) > 0.001f
                || MathF.Abs(vertices.Max(vertex => vertex.Position.Y) - top) > 0.001f)
                throw new Exception("Entrance frame did not preserve its full bounds, or shop height changed");
        }
        foreach (uint index in mesh.Indices)
            if (index >= mesh.Vertices.Length) throw new Exception("Entrance marker has an invalid vertex index");
        int lowerTriangles = 0, headerTriangles = 0;
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            var a = mesh.Vertices[mesh.Indices[i]];
            var b = mesh.Vertices[mesh.Indices[i + 1]];
            var c = mesh.Vertices[mesh.Indices[i + 2]];
            if (a.Color.Blue != 0) continue;
            var minimum = Vector3.Min(a.Position, Vector3.Min(b.Position, c.Position));
            var maximum = Vector3.Max(a.Position, Vector3.Max(b.Position, c.Position));
            if (minimum.Y >= 10.5f - 0.001f) { headerTriangles++; continue; }
            lowerTriangles++;
            var size = maximum - minimum;
            // Each frame piece spans only one axis across the opening. A filled panel spans two.
            if (new[] { size.X, size.Y, size.Z }.Count(value => value > 0.051f) > 1)
                throw new Exception("A filled panel obscures the transparent lower portion of an entrance marker");
        }
        if (lowerTriangles == 0 || headerTriangles == 0) throw new Exception("Entrance frame or opaque header is missing");
        Console.WriteLine("PASS: entrance and exit markers retain opaque top 25% and thin lower frames with open sightlines; shops retain full height");
    }
    // Check that every surviving triangle can still address the vertex array.
    private static void Validate(TrackMeshData mesh) {
        foreach(var v in mesh.Vertices)
            if(!float.IsFinite(v.Position.X)||!float.IsFinite(v.Position.Y)||!float.IsFinite(v.Position.Z))throw new Exception("Non-finite vertex survived rollback");
        foreach(uint i in mesh.Indices)if(i>=mesh.Vertices.Length)throw new Exception("Index escaped remaining vertices");
    }
}
