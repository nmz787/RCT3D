using System;
using System.IO;
using System.Text.Json;

namespace RCT3D.Configuration;

internal sealed record ControlsSettings(bool UseArrowKeys = false, bool ToggleMouseLook = false, bool AltToStrafe = false);

internal sealed class ControlsSettingsStore
{
	private readonly string settingsPath = Path.Combine(
		Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
		"RCT3DViewer", "controls.json");

	// Use the default bindings if the preferences are missing or unreadable.
	public ControlsSettings Load()
	{
		try
		{
			return File.Exists(settingsPath)
				? JsonSerializer.Deserialize<ControlsSettings>(File.ReadAllText(settingsPath)) ?? new()
				: new();
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
		{
			return new();
		}
	}

	// Write beside the destination so a partial write cannot replace the current file.
	public void Save(ControlsSettings settings)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
		string temporaryPath = settingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings));
			File.Move(temporaryPath, settingsPath, overwrite: true);
		}
		finally
		{
			if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
		}
	}
}
