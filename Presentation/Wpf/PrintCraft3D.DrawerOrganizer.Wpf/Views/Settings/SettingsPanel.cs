using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PrintCraft3D.Commands;
using PrintCraft3D.DrawerOrganizer.Editing;

namespace PrintCraft3D.DrawerOrganizer.Views.Settings;

/// <summary>A group of settings. Shows the active project and turns input into commands.</summary>
abstract class SettingsPanel
{
    bool refreshing;

    protected SettingsPanel(FrameworkElement root, DrawerSession session, IUnitPreferences units)
    {
        ViewParts.Bind(this, root);
        (Session, Units) = (session, units);
    }

    protected DrawerSession Session { get; }
    protected IUnitPreferences Units { get; }
    protected OrganizerProject Project => Session.Active.Project;

    /// <param name="force">Also overwrite a box the user is typing in.</param>
    public void Refresh(bool force = false)
    {
        bool nested = refreshing;
        refreshing = true;
        try { Show(Session.Active, force); }
        finally { refreshing = nested; }
    }

    protected abstract void Show(OrganizerDocument document, bool force);

    protected void Run(params ICommand[] commands)
    {
        if (Session.Execute(commands).Outcome != CommandOutcome.Applied) Refresh(force: true);
    }

    protected NumberField Number(TextBox box, Action commit, bool commitOnLeave = true) => new(box, Units, commit, commitOnLeave);

    /// <summary>Calls the handler when the user changes the selection, but not when <see cref="Show"/> does.</summary>
    protected void OnSelected(Selector selector, Action<int> handler) => selector.SelectionChanged += (_, _) =>
    {
        if (!refreshing && selector.SelectedIndex >= 0) handler(selector.SelectedIndex);
    };

    protected void OnToggled(ToggleButton toggle, Action<bool> handler)
    {
        void Toggled(object sender, RoutedEventArgs e) { if (!refreshing) handler(toggle.IsChecked == true); }
        toggle.Checked += Toggled;
        toggle.Unchecked += Toggled;
    }
}
