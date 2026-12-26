using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Esl.ViewModels;

namespace Esl.Launcher.Views;

public partial class ServerRolesPage : UserControl
{
    public ServerRolesPage()
    {
        InitializeComponent();
        // The view model lives longer than the page.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ServerRolesViewModel old)
                PropertyChangedEventManager.RemoveHandler(old, ShowNewRole, nameof(ServerRolesViewModel.NewRole));
            if (e.NewValue is ServerRolesViewModel page)
                PropertyChangedEventManager.AddHandler(page, ShowNewRole, nameof(ServerRolesViewModel.NewRole));
        };
    }

    /// <summary>A new role comes at the end of the list: goes there and marks its name, so that it can be changed at once.</summary>
    private void ShowNewRole(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (DataContext is not ServerRolesViewModel { NewRole: RoleRow role } || Roles.ItemContainerGenerator.ContainerFromItem(role) is not ContentPresenter row)
            return;
        row.BringIntoView();
        if (row.ContentTemplate.FindName("NameBox", row) is TextBox name)
        {
            name.Focus();
            name.SelectAll();
        }
    }, DispatcherPriority.Input);
}
