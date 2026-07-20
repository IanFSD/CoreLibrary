using System;

namespace CoreLibrary;

/// <summary>
/// Declares whether this BepInEx plugin mod affects gameplay in a way that would
/// give players an unfair advantage and should disable online features such as
/// leaderboard submission.
///
/// Apply at assembly level in your Plugin.cs:
///   [assembly: AffectsGameplay(false)]   // cosmetic-only mod — leaderboard stays enabled
///   [assembly: AffectsGameplay(true)]    // gameplay-changing mod — leaderboard disabled
///
/// If this attribute is absent the WMO Mod Loader defaults to AffectsGameplay = true
/// (safest assumption for unknown DLLs).
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]
public sealed class AffectsGameplayAttribute : Attribute
{
    /// <summary>
    /// Whether this mod affects gameplay. Defaults to true.
    /// </summary>
    public bool Value { get; }

    public AffectsGameplayAttribute(bool value = true)
    {
        Value = value;
    }
}
