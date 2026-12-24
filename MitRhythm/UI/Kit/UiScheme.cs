namespace MitRhythm.UI;

/// <summary>
/// The colours MitRhythm's windows draw with: one set per light / dark and mode colour, built by <see cref="Theme"/>.
/// Roles: surfaces (page, cards, bars), content on them, primary / secondary / tertiary accents, outlines and the
/// status colours.
/// </summary>
internal sealed class UiScheme
{
	public bool IsLight { get; init; }

	public Vector4 Primary { get; init; }
	public Vector4 OnPrimary { get; init; }
	public Vector4 PrimaryContainer { get; init; }
	public Vector4 OnPrimaryContainer { get; init; }
	public Vector4 PrimaryFixedDim { get; init; }
	public Vector4 InversePrimary { get; init; }

	public Vector4 Secondary { get; init; }
	public Vector4 OnSecondary { get; init; }
	public Vector4 SecondaryContainer { get; init; }
	public Vector4 OnSecondaryContainer { get; init; }

	public Vector4 Tertiary { get; init; }
	public Vector4 OnTertiary { get; init; }
	public Vector4 TertiaryContainer { get; init; }
	public Vector4 OnTertiaryContainer { get; init; }

	public Vector4 Surface { get; init; }
	public Vector4 SurfaceDim { get; init; }
	public Vector4 SurfaceBright { get; init; }
	public Vector4 OnSurface { get; init; }
	public Vector4 SurfaceContainerLowest { get; init; }
	public Vector4 SurfaceContainerLow { get; init; }
	public Vector4 SurfaceContainer { get; init; }
	public Vector4 SurfaceContainerHigh { get; init; }
	public Vector4 SurfaceContainerHighest { get; init; }
	public Vector4 OnSurfaceVariant { get; init; }
	public Vector4 InverseSurface { get; init; }
	public Vector4 InverseOnSurface { get; init; }

	public Vector4 Outline { get; init; }
	public Vector4 OutlineVariant { get; init; }
	public Vector4 Scrim { get; init; }
	public Vector4 Shadow { get; init; }

	public Vector4 Error { get; init; }
	public Vector4 OnError { get; init; }
	public Vector4 ErrorContainer { get; init; }
	public Vector4 OnErrorContainer { get; init; }

	public Vector4 Warning { get; init; }
	public Vector4 OnWarning { get; init; }
	public Vector4 WarningContainer { get; init; }
	public Vector4 OnWarningContainer { get; init; }

	public Vector4 Success { get; init; }
	public Vector4 OnSuccess { get; init; }
	public Vector4 SuccessContainer { get; init; }
	public Vector4 OnSuccessContainer { get; init; }

	public Vector4 Info { get; init; }
	public Vector4 OnInfo { get; init; }
	public Vector4 InfoContainer { get; init; }
	public Vector4 OnInfoContainer { get; init; }
}
