using RCT3D.Interop.Models;
using RCT3D.Render.Rides.Supports;
using RCT3D.Render.Rides.Tracks;
using RCT3D.Render.Rides.Tracks.Builders;
using System.Numerics;

namespace RCT3D.Render.Rides.Definitions;

internal class HybridCoaster : RideDefinition
{
    private static readonly TrackRailSpecularData RailSpecular = new(90, 40);
    private static readonly TrackRgba8 BraceColor = new(240, 240, 240, 255);
    private static readonly TrackRailSpecularData BraceSpecular = new(80, 255);


    public HybridCoaster() : base(RCTRideType.HybridCoaster)
    {
        CenterlineHeightOffset = 1f;

        SupportStyle = RideSupportStyle.WoodenTruss;

        StationBuilder = new DefaultTrackStationBuilder();
    }

    protected override TrackPart GetTrackShape(RCTTrackElementData track)
    {
        const float railSeparation = 0.6f;
        const float railHalfWidth = 0.14f;
        const float railHalfHeight = 0.10f;

        var part = new TrackPart {
            BraceInterval = 3.0f,
        };

        const float railCenterY = -railHalfHeight;

        // left
        part.AppendRailPart.Box(-railSeparation, railCenterY, railHalfWidth, railHalfHeight, shape => {
            shape.Swatch = TrackRailSwatch.Main;
            shape.Specular = RailSpecular;
        });

        // right
        part.AppendRailPart.Box( railSeparation, railCenterY, railHalfWidth, railHalfHeight, shape => {
            shape.Swatch = TrackRailSwatch.Main;
            shape.Specular = RailSpecular;
        });

        const float braceHalfHeight = 0.10f;
        const float braceHalfWidth = 0.07f;
        const float braceCenterY = railCenterY - railHalfHeight - braceHalfHeight;

        part.AppendBracePart.Box(
            new Vector3(0f, braceCenterY, 0f),
            new Vector3(1.5f, braceHalfHeight, braceHalfWidth),
            shape => {
                shape.Color = BraceColor;
                shape.Specular = BraceSpecular;
            });

        return part;
    }
}
