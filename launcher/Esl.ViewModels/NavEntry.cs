using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// One line of the navigation. Both sides are there at once: choosing an entry also chooses its side. Side is
/// null for the help, which works for the side that was used last. Several entries can share one page.
/// </summary>
public sealed record NavEntry(string Title, string Glyph, string Group, Side? Side, PageViewModel Page)
{
    /// <summary>What a screen reader reads out: "Mods" alone is there twice.</summary>
    public override string ToString() => Group.Length > 0 ? $"{Group}: {Title}" : Title;
}

/// <summary>Signs of Segoe Fluent Icons that view models choose. Fixed ones stand in the XAML.</summary>
public static class Glyphs
{
    public const string Mods = "\uE74C";
    public const string OtherLoaders = "\uE71B";
    public const string Overview = "\uE80F";
    public const string Roles = "\uE716";
    public const string Settings = "\uE713";
    public const string Help = "\uE897";
    public const string Game = "\uE7FC";
    public const string Server = "\uE968";

    // State of a mod
    public const string Off = "\uE7E8";
    public const string Paused = "\uE769";
    public const string NextStart = "\uE823";
    public const string Info = "\uE946";
    public const string Good = "\uE73E";
    public const string Attention = "\uE7BA";
    public const string Problem = "\uE783";
}
