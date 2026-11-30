using System;
using System.IO;
using System.Linq;
using System.Numerics;
using RCT3D.Interop.Models;
using RCT3D.Render;
using RCT3D.Render.Rides;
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
        if (args.Length > 0) return ControlsProbe.Run(args[0]);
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
        return 0;
    }
    // Check that every surviving triangle can still address the vertex array.
    private static void Validate(TrackMeshData mesh) {
        foreach(var v in mesh.Vertices)
            if(!float.IsFinite(v.Position.X)||!float.IsFinite(v.Position.Y)||!float.IsFinite(v.Position.Z))throw new Exception("Non-finite vertex survived rollback");
        foreach(uint i in mesh.Indices)if(i>=mesh.Vertices.Length)throw new Exception("Index escaped remaining vertices");
    }
}
