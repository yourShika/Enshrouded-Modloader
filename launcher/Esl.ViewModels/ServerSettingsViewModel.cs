using System.Collections.ObjectModel;
using System.Globalization;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The settings of the server itself: name, chat, difficulty, network.</summary>
public sealed class ServerSettingsViewModel : ServerFileViewModel
{
    private IReadOnlyList<Choice> slotChoices = Array.Empty<Choice>();
    private IReadOnlyList<Choice> voiceChoices = ToChoices(ServerConfig.VoiceChatModes);
    private IReadOnlyList<Choice> presetChoices = ToChoices(ServerConfig.Presets);
    private bool hasTextChat;
    private bool hasVoiceChat;
    private bool usesOwnValues;
    private bool hasChangedValues;
    private string tagsText = "";

    internal ServerSettingsViewModel(ShellViewModel shell) : base(shell, "Einstellungen")
    {
        Name = new SavedInput<string>("", text => SaveText("name", "Name", text));
        Port = new SavedInput<string>("", text => SaveAsync($"Gespeichert: Port {text.Trim()}.",
            // What is no number gets the same answer as a wrong one.
            install => ServerConfig.SetNumber(install, "queryPort", int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int port) ? port : 0)));
        Address = new SavedInput<string>("", text => SaveText("ip", "IP-Adresse", text));
        Slots = new SavedInput<Choice>(ToChoice(ServerConfig.MaxSlots), choice => SaveAsync($"Gespeichert: {(choice.Id == "1" ? "1 Platz" : $"{choice.Id} Plätze")}.",
            install => ServerConfig.SetNumber(install, "slotCount", int.Parse(choice.Id, CultureInfo.InvariantCulture))));
        VoiceMode = new SavedInput<Choice>(voiceChoices[0], choice => SaveChoice("voiceChatMode", "Wer dich im Sprachchat hört", choice));
        Preset = new SavedInput<Choice>(presetChoices[0], choice => SaveChoice("gameSettingsPreset", "Schwierigkeit", choice));
        Preset.PropertyChanged += (_, _) => Raise(nameof(PresetHelp));
        TextChatCommand = new Command(() => SwitchAsync("enableTextChat", "Textchat", !HasTextChat), oneAtATime: true);
        VoiceChatCommand = new Command(() => SwitchAsync("enableVoiceChat", "Sprachchat", !HasVoiceChat), oneAtATime: true);
        ResetAllCommand = new Command(AskResetAll);
        TagGroups = new TagGroup[]
        {
            new("Worum es geht", ServerConfig.Tags.Take(4).Select(ToRow).ToList()),
            new("Sprachen", ServerConfig.Tags.Skip(4).Select(ToRow).ToList()),
        };
        Groups = ServerConfig.Groups.Select(g => new DifficultyGroup(g)).ToList();

        TagRow ToRow(SettingChoice tag) => new(tag.Value, tag.Label, new Command(() => SwitchTagAsync(tag)));
    }

    // --- general ---

    public SavedInput<string> Name { get; }

    public IReadOnlyList<Choice> SlotChoices { get => slotChoices; private set => SetList(ref slotChoices, value, nameof(SlotChoices)); }
    public SavedInput<Choice> Slots { get; }

    public bool HasTextChat { get => hasTextChat; private set => Set(ref hasTextChat, value); }
    public Command TextChatCommand { get; }
    public bool HasVoiceChat { get => hasVoiceChat; private set => Set(ref hasVoiceChat, value); }
    public Command VoiceChatCommand { get; }

    public IReadOnlyList<Choice> VoiceChoices { get => voiceChoices; private set => SetList(ref voiceChoices, value, nameof(VoiceChoices)); }
    public SavedInput<Choice> VoiceMode { get; }

    /// <summary>The chosen tags in words.</summary>
    public string TagsText { get => tagsText; private set => Set(ref tagsText, value); }
    public IReadOnlyList<TagGroup> TagGroups { get; }

    // --- difficulty ---

    public IReadOnlyList<Choice> PresetChoices { get => presetChoices; private set => SetList(ref presetChoices, value, nameof(PresetChoices)); }
    public SavedInput<Choice> Preset { get; }

    public string PresetHelp => Preset.Value.Id switch
    {
        "Default" => "So ist das Spiel gedacht. Gut für die erste Runde.",
        "Relaxed" => "Weniger Gegner, mehr Rohstoffe und mehr Beute.",
        "Hard" => "Mehr Gegner, und sie greifen eher an.",
        "Survival" => "Gegner greifen eher an, und das Überleben selbst wird schwerer.",
        ServerConfig.OwnPreset => "Du stellst jeden Wert selbst ein.",
        _ => "",
    } + (Preset.Value.Id == ServerConfig.OwnPreset ? "" : " Einzelne Werte kannst du mit „Eigene“ einstellen.");

    /// <summary>The server only looks at the single values with the preset "Eigene".</summary>
    public bool UsesOwnValues { get => usesOwnValues; private set => Set(ref usesOwnValues, value); }
    public IReadOnlyList<DifficultyGroup> Groups { get; }
    public bool HasChangedValues { get => hasChangedValues; private set => Set(ref hasChangedValues, value); }
    public Command ResetAllCommand { get; }

    // --- network ---

    public SavedInput<string> Port { get; }
    public SavedInput<string> Address { get; }

    private protected override void Show(ServerSettings settings)
    {
        Name.Update(settings.Name);
        SlotChoices = Numbers(1, ServerConfig.MaxSlots, settings.SlotCount);
        Slots.Update(ToChoice(settings.SlotCount));
        HasTextChat = settings.EnableTextChat;
        HasVoiceChat = settings.EnableVoiceChat;
        VoiceChoices = ToChoices(ServerConfig.VoiceChatModes, settings.VoiceChatMode);
        VoiceMode.Update(VoiceChoices.First(c => c.Id == settings.VoiceChatMode));
        foreach (TagRow tag in TagGroups.SelectMany(g => g.Tags))
            tag.IsOn = settings.Tags.Contains(tag.Id);
        TagsText = settings.Tags.Count == 0 ? "Keine ausgewählt" : string.Join(", ", settings.Tags.Select(t => ServerConfig.FindChoice(ServerConfig.Tags, t)?.Label ?? t));

        PresetChoices = ToChoices(ServerConfig.Presets, settings.Preset);
        Preset.Update(PresetChoices.First(c => c.Id == settings.Preset));
        UsesOwnValues = settings.UsesOwnSettings;
        foreach (DifficultyGroup group in Groups)
            group.Update(settings.GameSettings.Where(s => s.Group == group.Title).ToList(), s => new DifficultyRow(this, s));
        HasChangedValues = settings.GameSettings.Any(s => !s.IsDefault);

        Port.Update(settings.QueryPort.ToString(CultureInfo.InvariantCulture));
        Address.Update(settings.Ip);
    }

    // The values of the difficulty are never refused for what they are.
    private protected override void DropInputs()
    {
        foreach (SavedInput<string> text in new[] { Name, Port, Address })
            text.Drop();
        foreach (SavedInput<Choice> choice in new[] { Slots, VoiceMode, Preset })
            choice.Drop();
    }

    /// <summary>One value of the difficulty.</summary>
    internal Task<string> SaveAsync(GameSetting setting, double value) =>
        SaveAsync($"Gespeichert: „{setting.Label}“ ist jetzt {(setting.Kind == SettingKind.Choice ? $"„{setting.TextOf(value)}“" : setting.TextOf(value))}.", install => ServerConfig.SetGameSetting(install, setting.Key, value));

    /// <summary>The known values, and the present one if it is of a newer server.</summary>
    internal static IReadOnlyList<Choice> ToChoices(IReadOnlyList<SettingChoice> known, string? present = null)
    {
        List<Choice> choices = known.Select(c => new Choice(c.Value, c.Label)).ToList();
        if (present != null && choices.All(c => c.Id != present))
            choices.Insert(0, new Choice(present, present.Length > 0 ? present : "Nicht gesetzt"));
        return choices;
    }

    private Task<string> SaveText(string key, string label, string text) => SaveAsync($"Gespeichert: {label} „{text.Trim()}“.", install => ServerConfig.SetText(install, key, text));

    private Task<string> SaveChoice(string key, string label, Choice choice) => SaveAsync($"Gespeichert: „{label}“ ist jetzt „{choice.Name}“.", install => ServerConfig.SetText(install, key, choice.Id));

    private Task SwitchAsync(string key, string label, bool on) => SayRefusal(SaveAsync($"Gespeichert: {label} ist jetzt {(on ? "an" : "aus")}.", install => ServerConfig.SetFlag(install, key, on)));

    private Task SwitchTagAsync(SettingChoice tag) => SayRefusal(SaveAsync(install =>
    {
        List<string> tags = ServerConfig.Read(install).Tags.ToList();
        bool on = !tags.Remove(tag.Value);
        ServerConfig.SetTags(install, on ? tags.Append(tag.Value).ToList() : tags);
        return ($"Gespeichert: Schlagwort „{tag.Label}“ {(on ? "ist dabei" : "ist weg")}.", null);
    }));

    private void AskResetAll() => Shell.Ask("Alle Werte zurücksetzen?", "Deine eigenen Werte gehen verloren. Danach spielt sich der Server wie mit „Standard“.", "Zurücksetzen",
        () => SayRefusal(SaveAsync("Alle Werte stehen wieder auf Standard.", ServerConfig.ResetGameSettings)), isDangerous: true);

    /// <summary>For what has no place of its own for a reason.</summary>
    private async Task SayRefusal(Task<string> saving)
    {
        string refusal = await saving;
        if (refusal.Length > 0)
            Shell.Show(refusal, Tone.Problem);
    }

    // The same list again would only make the selection flicker.
    private void SetList(ref IReadOnlyList<Choice> list, IReadOnlyList<Choice> next, string name)
    {
        if (!list.SequenceEqual(next))
            Set(ref list, next, name);
    }
}

public sealed record TagGroup(string Title, IReadOnlyList<TagRow> Tags);

/// <summary>A word that players can filter the list of servers by.</summary>
public sealed class TagRow : ObservableObject
{
    private bool isOn;

    internal TagRow(string id, string label, Command toggle)
    {
        Id = id;
        Label = label;
        ToggleCommand = toggle;
    }

    internal string Id { get; }
    public string Label { get; }
    public bool IsOn { get => isOn; internal set => Set(ref isOn, value); }
    public Command ToggleCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;
}

/// <summary>A part of the difficulty that can be folded.</summary>
public sealed class DifficultyGroup : ObservableObject
{
    private bool isOpen;
    private string changed = "";

    internal DifficultyGroup(string title) => Title = title;

    public string Title { get; }
    public ObservableCollection<DifficultyRow> Rows { get; } = new();
    public bool IsOpen { get => isOpen; set => Set(ref isOpen, value); }
    /// <summary>"2 geändert", so that a folded group does not hide it.</summary>
    public string Changed { get => changed; private set => Set(ref changed, value); }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Changed.Length > 0 ? $"{Title}, {Changed}" : Title;

    internal void Update(IReadOnlyList<GameSetting> settings, Func<GameSetting, DifficultyRow> create)
    {
        Rows.Sync(settings, (row, s) => row.Key == s.Key, create, (row, s) => row.Update(s));
        int count = settings.Count(s => !s.IsDefault);
        Changed = count == 0 ? "" : $"{count} geändert";
    }
}

/// <summary>One value of the difficulty: a slider, a switch or a choice.</summary>
public sealed class DifficultyRow : ObservableObject
{
    private GameSetting setting;

    internal DifficultyRow(ServerSettingsViewModel page, GameSetting setting)
    {
        this.setting = setting;
        Number = new SavedInput<double>(setting.Value, value => page.SaveAsync(this.setting, value));
        Selected = new SavedInput<Choice>(ChoiceOf(setting), choice => page.SaveAsync(this.setting, PlaceOf(choice)));
        ToggleCommand = new Command(() => page.SaveAsync(this.setting, IsOn ? 0 : 1), oneAtATime: true);
        ResetCommand = new Command(() => page.SaveAsync(this.setting, this.setting.Default), oneAtATime: true);
    }

    internal string Key => setting.Key;
    public string Label => setting.Label;

    /// <summary>What it does, and the usual value if this one is another.</summary>
    public string Help => IsChanged ? $"{setting.Help} Üblich: {setting.DefaultText}." : setting.Help;

    public bool IsSlider => !IsSwitch && !IsChoice;
    public bool IsSwitch => setting.Kind == SettingKind.Bool;
    public bool IsChoice => setting.Kind == SettingKind.Choice;

    public double Min => setting.Min;
    public double Max => setting.Max;
    public double Step => setting.Step;
    public double BigStep => setting.Step * 5;
    public string Unit => setting.Kind switch { SettingKind.Factor => "%", SettingKind.Minutes => "Min.", _ => "" };
    public SavedInput<double> Number { get; }

    public bool IsOn => setting.Value != 0;
    public Command ToggleCommand { get; }

    public IReadOnlyList<Choice> Choices => ServerSettingsViewModel.ToChoices(setting.Choices, IsChoice && setting.Value < 0 ? setting.FileValue : null);
    public SavedInput<Choice> Selected { get; }

    public bool IsChanged => !setting.IsDefault;
    public Command ResetCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    internal void Update(GameSetting next)
    {
        if (setting == next)
            return;
        setting = next;
        Raise("");
        Number.Update(next.Value);
        Selected.Update(ChoiceOf(next));
    }

    private double PlaceOf(Choice choice) => setting.Choices.ToList().FindIndex(c => c.Value == choice.Id);

    private static Choice ChoiceOf(GameSetting setting) => setting.Kind != SettingKind.Choice ? new Choice("", "")
        : setting.Value >= 0 ? new Choice(setting.Choices[(int)setting.Value].Value, setting.ValueText) : new Choice(setting.FileValue, setting.FileValue);
}
