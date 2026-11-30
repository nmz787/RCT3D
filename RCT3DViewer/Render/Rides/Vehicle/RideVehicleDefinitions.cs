using RCT3D.Interop.Models;
using System.Numerics;
using System.Text.Json;

namespace RCT3D.Render.Rides.Vehicle;

internal static class RideVehicleDefinitions
{
    private static readonly RideVehicleCarDefinition defaultDefinition = new();
    private static Dictionary<(uint ObjectIdHash, byte VehicleType), RideVehicleCarDefinition> definitions = new();

    private static readonly JsonDocumentOptions jsonOptions = new() {
        CommentHandling = JsonCommentHandling.Skip,
    };

    public static void Initialize(string openRCT2Path) =>
        definitions = CreateDefinitions(Path.Combine(openRCT2Path, "object"));

    internal static IEnumerable<RideVehicleCarDefinition> AllDefinitions => definitions.Values.Distinct();

    public static RideVehicleCarDefinition Resolve(in RCTVehicleData vehicle) =>
        definitions.GetValueOrDefault((vehicle.ObjectIdHash, vehicle.VehicleType), defaultDefinition);


    private static Dictionary<(uint ObjectIdHash, byte VehicleType), RideVehicleCarDefinition> CreateDefinitions(string objectDirectory)
    {
        var result = new Dictionary<(uint ObjectIdHash, byte VehicleType), RideVehicleCarDefinition>();
        var objectIndex = RideVehicleObjectIndex.Load(objectDirectory);
        var definitionNames = new HashSet<string>(StringComparer.Ordinal);

        var directory = Path.Combine(AppContext.BaseDirectory, "Rides", "Vehicles");
        var files = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal).ToArray();

        if (files.Length == 0)
            throw new InvalidDataException($"No vehicle definitions found in '{directory}'.");

        foreach (var file in files) {
            try {
                using var document = JsonDocument.Parse(File.ReadAllText(file), jsonOptions);
                var carsElement = document.RootElement.GetProperty("cars");

                if (carsElement.ValueKind != JsonValueKind.Array || carsElement.GetArrayLength() is 0 or > 256)
                    throw new InvalidDataException("'cars' must contain between 1 and 256 car definitions.");

                var name = Path.GetFileNameWithoutExtension(file);
                var key = RideVehicleObjectIndex.NormalizeName(name);
                if (!definitionNames.Add(key))
                    throw new InvalidDataException($"Duplicate normalized vehicle filename '{name}'.");

                if (!objectIndex.TryGetValue(key, out var identifiers) || identifiers.Count == 0)
                    throw new InvalidDataException($"No ride object matches '{name}' in '{objectDirectory}'. "
                        + "Name this JSON after the object's English name (en-GB, or en-US if absent), ignoring spaces and punctuation.");

                var cars = carsElement.EnumerateArray().Select(ReadCar).ToArray();
                foreach (var identifier in identifiers)
                    Add(identifier, cars);
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException
                or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException) {
                throw new InvalidDataException($"Invalid vehicle definition '{file}': {exception.Message}", exception);
            }
        }

        return result;

        void Add(string? identifier, RideVehicleCarDefinition[] cars) {
            if (string.IsNullOrWhiteSpace(identifier))
                throw new InvalidDataException("Object identifiers must not be empty.");

            var objectHash = MaterialLibraryBuilder.HashObjectId(identifier);

            for (var index = 0; index < cars.Length; index++) {
                if (!result.TryAdd((objectHash, checked((byte)index)), cars[index]))
                    throw new InvalidDataException($"Duplicate vehicle mapping for '{identifier}' (hash {objectHash:X8}), car type {index}.");
            }
        }
    }

    private static RideVehicleCarDefinition ReadCar(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Each car definition must be an object.");

        var definition = new RideVehicleCarDefinition();

        if (TryReadVector3(element, out var newSize)) {
            definition.Size = newSize;
        }

        if (element.TryGetProperty("modelScale", out var scaleElement)) {
            definition.ModelScale = scaleElement.GetSingle();

            if (!float.IsFinite(definition.ModelScale) || definition.ModelScale <= 0.0f)
                throw new InvalidDataException("Car 'modelScale' must be finite and greater than zero.");
        }

        if (element.TryGetProperty("cameraOffsets", out var cameraOffsetsElement)) {
            var offsets = new List<Vector3>();

            foreach (var offsetElement in cameraOffsetsElement.EnumerateArray()) {
                if (offsetElement.ValueKind != JsonValueKind.Array || offsetElement.GetArrayLength() != 3)
                    throw new InvalidDataException("Each camera offset must be an array of three numbers.");

                var offset = new Vector3(offsetElement[0].GetSingle(), offsetElement[1].GetSingle(), offsetElement[2].GetSingle());
                if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || !float.IsFinite(offset.Z))
                    throw new InvalidDataException("Camera offsets must be finite.");

                offsets.Add(offset);
            }

            definition.CameraOffsets = offsets.ToArray();
        }

        if (element.TryGetProperty("model", out var modelElement))
            definition.Model = modelElement.GetString();

        if (element.TryGetProperty("paintStyle", out var paintStyle))
            definition.PaintStyle = paintStyle.GetByte();

        definition.LocalOffset = ReadOffset("localOffset", defaultDefinition.LocalOffset);
        definition.WorldOffset = ReadOffset("worldOffset", defaultDefinition.WorldOffset);

        return definition;

        float ReadOffset(string name, float fallback) {
            var value = element.TryGetProperty(name, out var property) ? property.GetSingle() : fallback;
            if (float.IsFinite(value)) return value;

            throw new InvalidDataException($"Car '{name}' must be finite.");
        }
    }

    private static bool TryReadVector3(JsonElement parentElement, out Vector3 value)
    {
        if (!parentElement.TryGetProperty("size", out var childElement)) {
            value = default;
            return false;
        }

        if (childElement.ValueKind != JsonValueKind.Array || childElement.GetArrayLength() != 3)
            throw new InvalidDataException("Element must contain three numbers.");

        value = new Vector3(childElement[0].GetSingle(), childElement[1].GetSingle(), childElement[2].GetSingle());

        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z) || value.X <= 0 || value.Y <= 0 || value.Z <= 0)
            throw new InvalidDataException("Car size must be finite and greater than zero.");

        return true;
    }
}
