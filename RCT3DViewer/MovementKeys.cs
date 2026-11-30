using System.Numerics;
using Silk.NET.Input;

namespace RCT3D;

// Share the selected movement layout between both camera modes and input release checks.
internal readonly record struct MovementKeys(Key Forward, Key Backward, Key Left, Key Right)
{
	public static MovementKeys For(bool useArrowKeys) => useArrowKeys
		? new(Key.Up, Key.Down, Key.Left, Key.Right)
		: new(Key.W, Key.S, Key.A, Key.D);

	public bool AnyPressed(IKeyboard keyboard) => keyboard.IsKeyPressed(Forward)
		|| keyboard.IsKeyPressed(Backward) || keyboard.IsKeyPressed(Left) || keyboard.IsKeyPressed(Right);

	// Return right and forward input as signed axes so opposite keys cancel.
	public Vector2 Read(IKeyboard keyboard) => new(
		(keyboard.IsKeyPressed(Right) ? 1f : 0f) - (keyboard.IsKeyPressed(Left) ? 1f : 0f),
		(keyboard.IsKeyPressed(Forward) ? 1f : 0f) - (keyboard.IsKeyPressed(Backward) ? 1f : 0f));
}
