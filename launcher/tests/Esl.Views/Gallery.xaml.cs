using System.Windows.Controls;
using Esl.ViewModels;

namespace Esl.Views;

public partial class Gallery : UserControl
{
    public Gallery()
    {
        InitializeComponent();
        Command nothing = new(() => { });
        Notices.ItemsSource = new[]
        {
            new Notice("Loot Magnet 2.0.0 ist installiert und eingeschaltet.", Tone.Good),
            new Notice("Alle Mods sind gerade ausgeschaltet.", Tone.Attention, "Wieder einschalten", nothing),
            new Notice("ESL Loader fehlt im Ordner. Ohne ihn startet keine dieser Mods.", Tone.Problem, "ESL Loader einrichten", nothing),
            new Notice("Der Server läuft. Zum Ändern bitte zuerst stoppen.", Tone.Neutral),
        };
    }
}
