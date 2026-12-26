# Building a page

Short guide for the window of the launcher. `tests/Esl.Views/Gallery.xaml` shows every building block, `Esl.Views` draws it as `00-bausteine.png`. Look there first.

## Where things are

| File | Content |
| --- | --- |
| `Theme/Light.xaml`, `Theme/Dark.xaml` | Colours by role. Both have the same keys |
| `Theme/Sizes.xaml` | Font sizes. They grow with the text size of Windows |
| `Theme/Controls.xaml` | Texts, buttons, switch, lists, tabs, menus, scroll bars |
| `Theme/Parts.xaml` | Page frame, fields, password, slider, notice, drop area, dialog |
| `Controls/` | Our own controls, in XAML with `xmlns:c="clr-namespace:Esl.Launcher.Controls"` |
| `MainView.xaml` | Navigation, start bar, messages, dialogs and the list which view model gets which page |

## Rules

- Colours and font sizes only through `DynamicResource`, never as a number. Styles through `StaticResource`.
- One `Primary` button per page at most. The start bar has its own.
- Spacing: 4 (label to input), 8 (between buttons, title to panel), 12 (rows), 16 (inside a panel, between fields), 24 (between sections).
- Content is at most 900 wide and starts at the left. `PageFrame` does that, do not set margins at the outside of a page.
- No fixed heights and no fixed widths for text. With 150 % text and 980 x 640 everything still has to fit: buttons in a `WrapPanel`, not beside a long text.
- Colour is never the only sign: `ToneIcon` and `ToneText` always together. Both, and `ToneBar`, take the state from a property `Tone` of the data context.
- A button that asks first ends with " …". Labels are verbs. No dashes as punctuation in visible texts.
- A control without text of its own needs `AutomationProperties.Name`, and a tooltip if it is an icon.

## Colours

| Key | For |
| --- | --- |
| `Window`, `Sidebar`, `Surface`, `SurfaceMuted`, `SurfaceHover` | Page, navigation and start bar, panel, quiet area, under the mouse |
| `RowHover`, `RowSelected` | Entries of lists |
| `Line`, `LineStrong` | Separators, borders of inputs (3:1) |
| `Text`, `TextMuted`, `TextDisabled` | Text, explanation, not possible |
| `Accent`, `AccentHover`, `OnAccent` | The one accent and the text on it |
| `Good`, `Attention`, `Problem`, each also with `Soft` | State as text or icon, `Soft` as the area behind it |

`Esl.Views` calculates the contrast of every text that is drawn and fails below 4.5.

## Styles

| For | Use |
| --- | --- |
| Title in a page | `SectionTitle`, margin `0,24,0,8` (the first one `0,0,0,8`) |
| Text | `Body`, `Muted` for explanations, `Caption` for a label |
| Normal button | no style |
| The one action of the page | `Primary` |
| Removing, after a question | `Danger` |
| Small side action | `Quiet` |
| Icon alone | `IconButton`, the glyph is the content |
| Button with icon and text | any of these with `c:Ui.Glyph="&#xE710;"` |
| Rare actions | `c:MenuButton` with a `ContextMenu` |
| A key of the keyboard | `c:KeyBox` (`KeyName` two-way, `KeyText` to show): click it, then press the key |
| Back to the default | `ResetButton`, left of the input; the row has `IsChanged` and `ResetCommand` |
| On and off, works at once | `local:CommandToggle` with `Switch` |
| Choose one of two | `Border` with `Segments`, in it `local:CommandToggle` with `Segment` |
| Area with fields | `Border` with `Panel` |
| Area with a list | `Border` with `ListPanel`, in it `Border` with `Row`. In an `ItemsControl` the lines come by themselves, rows written by hand outside a list need `BorderThickness="0,1,0,0"` from the second one on |
| Input, label above | `c:Field` |
| Input, label at the left | `c:Field` with `FieldRow` |
| Value to read | `HeaderedContentControl` with `Fact` |
| Nothing there yet | `StackPanel` with `EmptyState`, in it `EmptyIcon`, `SectionTitle`, `Body` and one button |
| Hint at the top of a page | bind an `ItemsControl` to `Notice` objects, the look comes by itself |
| Show only if | `Visibility="{Binding X, Converter={StaticResource Visible}}"`, `Hidden` for the opposite, `VisibleIfAny` for a count |

## A page

The view model derives from `PageViewModel`. `Read` runs in the background, the action it returns puts the values into the properties.

```csharp
public sealed class SampleViewModel : PageViewModel
{
    internal SampleViewModel(ShellViewModel shell) : base(shell, "Beispiel") =>
        SaveCommand = new Command(Save, oneAtATime: true);

    public string Name { get => name; set => Set(ref name, value); }
    public Command SaveCommand { get; }

    internal override Action Read(TargetState state)
    {
        string read = ReadNameFrom(state.Install);   // background
        return () => Name = read;                    // window
    }

    private Task Save()
    {
        Installation install = Shell.State!.Install;
        string wanted = Name;
        return Shell.RunAsync("Wird gespeichert …", () =>
        {
            Write(install, wanted);                  // background, may throw EslException
            return () => Shell.ShowForNextStart("Gespeichert.");
        });
    }
}
```

`Read` also runs again when files change and every time after `RunAsync`. A page with inputs must not overwrite what the user is typing. `NotReady` replaces the content by a sentence; set it to `""` in the same place when there is content again.

```xml
<UserControl x:Class="Esl.Launcher.Views.SamplePage" ... xmlns:c="clr-namespace:Esl.Launcher.Controls">
    <c:PageFrame>
        <c:PageFrame.Actions>
            <Button Content="_Speichern" Command="{Binding SaveCommand}" />
        </c:PageFrame.Actions>
        <StackPanel>
            <TextBlock Style="{StaticResource SectionTitle}" Margin="0,0,0,8" Text="Allgemein" />
            <Border Style="{StaticResource Panel}">
                <StackPanel>
                    <c:Field Header="Name" Help="So heißt der Server in der Liste." Error="{Binding NameError}">
                        <TextBox Text="{Binding Name}" />
                    </c:Field>
                    <c:Field Margin="0,16,0,0" Header="Passwort">
                        <c:SecretBox Text="{Binding Password}" CopyCommand="{Binding CopyCommand}" AutomationProperties.Name="Passwort" />
                    </c:Field>
                </StackPanel>
            </Border>
            <TextBlock Style="{StaticResource SectionTitle}" Margin="0,24,0,8" Text="Gegner" />
            <Border Style="{StaticResource ListPanel}">
                <Border Style="{StaticResource Row}">
                    <c:Field Style="{StaticResource FieldRow}" Header="Leben der Gegner">
                        <c:ValueSlider Width="230" Minimum="25" Maximum="400" Committed="{Binding Health}" />
                    </c:Field>
                </Border>
            </Border>
        </StackPanel>
    </c:PageFrame>
</UserControl>
```

Then one line in `MainView.xaml`: `<DataTemplate DataType="{x:Type vm:SampleViewModel}"><views:SamplePage /></DataTemplate>`.

- Title and button back come from the view model, the page does not draw them.
- `Open(page)` shows another page in the place of this one, for example the settings of a mod. It gets the button back.
- Tabs: derive from `TabbedPageViewModel`, set `Tabs`, use `<c:PageFrame IsScrolling="False"><TabControl Style="{StaticResource PageTabs}" /></c:PageFrame>`. Each tab has its own `PageFrame`.
- Text fields and `SecretBox` hand over their text when the focus leaves them, with Enter and before every command. `ValueSlider`: bind `Committed`, it changes when the user lets go.
- An input that is saved as soon as it is left: `SavedInput<T>` holds value and reason of a refusal, bind `X.Value` and `X.Error`. `ServerFileViewModel` is the base of the pages about `enshrouded_server.json`: read-only while the server runs, a refusal comes back for the field.
- `IDesktop.CopyText(text, isSecret: true)` for passwords: they stay out of the clipboard history.

## Messages, questions, dialogs

- `Shell.Show(text, Tone.Good)`: one line above the start bar. `Shell.ShowForNextStart(text)` adds the hint to restart if the game or server runs.
- `Shell.Ask(title, text, yesLabel, yes, isDangerous)`: before something that cannot be taken back easily.
- `Shell.Open(dialog)`: for input. Derive from `DialogViewModel` and give it a `DataTemplate` in `MainView.xaml` for what stands between title and buttons. In the dialog use `RunAsync` of the dialog: a refusal is then shown inside it, and the dialog cannot be closed before the work is done.

## Check

`Esl.Views.exe <folder>` draws all pages light, dark, at 980 x 640 and with 150 % text. It reports broken bindings, cut off texts, weak contrast and commands without a control. Every area has its own file in `tests/Esl.Views/Scenes`; add a scene for every new state there, then look at the pictures. `run-tests.ps1 -Scenes mods` draws only one area, `-Filter` runs only some tests.
