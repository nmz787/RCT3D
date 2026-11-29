using System;
using System.Collections.Generic;
using System.Text;
using RCT3D.Interop.Models;
using RCT3D.Render.Rides.Tracks;
using RCT3D.Render.Rides.Tracks.Builders;

namespace RCT3D.Render.Rides.Definitions;

internal class VirginiaReel : RideDefinition
{
    private static readonly TrackRailSpecularData PlatformSpecular = new(160, 0);

    public VirginiaReel() : base(RCTRideType.VirginiaReel)
    {
        //

        StationBuilder = new DefaultTrackStationBuilder();
    }

    protected override TrackPart GetTrackShape(RCTTrackElementData track)
    {
        const float baseHalfWidth = 0.80f;
        const float baseHalfHeight = 0.16f;

        var part = new TrackPart();

        part.AppendRailPart.Box(0f, -baseHalfHeight, baseHalfWidth, baseHalfHeight, shape => {
            shape.Swatch = TrackRailSwatch.Main;
            shape.Specular = PlatformSpecular;
        });

        // TODO: side walls

        return part;
    }
}
