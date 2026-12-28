using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using RemoteHubStudio.Application;
using RemoteHubStudio.Domain;
using RemoteHubStudio.Infrastructure;
using RemoteHubStudio.Infrastructure.ImportExport;
using RemoteHubStudio.Infrastructure.Launch;
using RemoteHubStudio.Infrastructure.Monitoring;
using RemoteHubStudio.Infrastructure.Persistence;
using RemoteHubStudio.Localization;
using RemoteHubStudio.UI.Controls;
using RemoteHubStudio.UI.Dialogs;
using RemoteHubStudio.UI.Dialogs.ConnectionEditors;
using RemoteHubStudio.UI.Main;

namespace RemoteHubStudio.Tests;

/// <summary>Verifies saved ordering through the real table and connection editor. / 通过真实表格与连接编辑器验证保存的排序。</summary>
internal static class ConnectionSortOrderUiRegression
{
    internal static void Run()
    {
        Exception? failure = null;
        Thread thread = new(() =>
        {
            string language = L.RequestedLanguage;
            try
            {
                VerifyTableOrdering();
                VerifyLegacyOrdering();
                VerifyMoveButtonScaling();
                foreach (string locale in new[] { "en", "zh-Hans" })
                {
                    L.SetLanguage(locale);
                    VerifyMoveButtons();
                    VerifyEditor();
                    VerifyCopyUsesCurrentEditorValues();
                    VerifyInvalidCopyAllowsNormalSave();
                }
            }
            catch (Exception exception) { failure = exception; }
            finally { L.SetLanguage(language); }
        }) { IsBackground = true, Name = "Connection sort-order UI regression" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(30))) throw new TimeoutException("Connection sort-order UI regression timed out.");
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        Console.WriteLine("CONNECTION_SORT_ORDER_UI_OK (group and connection moves, table ordering, legacy defaults, selection, search, editor Int32 values, copy from draft, validation and responsive layout in 2 languages)");
    }

    private static void VerifyMoveButtonScaling()
    {
        foreach (int width in new[] { 160, 800 })
        {
            using ReorderButtons panel = new();
            panel.CreateControl();
            panel.FitToWidth(panel.LogicalToDeviceUnits(width));
            panel.Scale(new SizeF(1.5F, 1.5F));
            panel.PerformLayout();
            Require(panel.Controls.Cast<Control>().All(button => panel.ClientRectangle.Contains(button.Bounds)),
                "DPI scaling clipped the movement commands.");
        }
    }

    private static void VerifyMoveButtons()
    {
        ConnectionGroup parent = new() { Name = "Parent" };
        ConnectionGroup a = new() { Name = "A", ParentId = parent.Id };
        ConnectionGroup b = new() { Name = "B", ParentId = parent.Id };
        ConnectionGroup c = new() { Name = "C", ParentId = parent.Id };
        ConnectionGroup leaf = new() { Name = "Leaf", ParentId = b.Id };
        ConnectionProfile favorite = Profile("Match star", 99, favorite: true);
        ConnectionProfile one = Profile("Match A", 0);
        ConnectionProfile two = Profile("Match B", 0);
        ConnectionProfile three = Profile("Match C", 0);
        ConnectionProfile hidden = Profile("Other", 0);
        one.GroupId = favorite.GroupId = parent.Id;
        two.GroupId = leaf.Id;
        three.GroupId = hidden.GroupId = a.Id;
        MemoryRepository repository = new([favorite, hidden, three, two, one], [leaf, c, b, a, parent]);
        WorkspaceService workspace = new(repository);
        workspace.InitializeAsync().GetAwaiter().GetResult();
        string name = "Local\\RemoteHubStudio.OrderTests." + Guid.NewGuid().ToString("N");
        using SingleInstanceCoordinator instance = new(name, name + ".Activate");
        AppDataPaths paths = new(Path.Combine(Path.GetTempPath(), "RemoteHubStudio.OrderTests", Guid.NewGuid().ToString("N")));
        using MainForm main = new(workspace, new ConnectionLaunchService(paths.TemporaryDirectory),
            new WorkspaceTransferService(), new ConnectionStatusService(), new ExpirationService(), paths, instance)
            { Opacity = 0, ShowInTaskbar = false };
        main.Show();
        AntdUI.Menu menu = Field<AntdUI.Menu>(main, "_navigation");
        menu.FindID("groups-root")!.Expand = true;
        menu.FindID("group:" + parent.Id)!.Expand = true;
        menu.Select(menu.FindID("group:" + parent.Id)!, false);

        using (GroupManagerForm groups = new(workspace) { Opacity = 0, ShowInTaskbar = false })
        {
            groups.Show();
            VerifyMoveLayout(groups, 600, 840);
            CheckDirections(groups, false, false);
            var table = Field<AntdUI.Table>(groups, "_table");
            void CheckGroups(params Guid[] ids)
            {
                Require(Field<List<Guid>>(groups, "_rowOrder").SequenceEqual(ids) &&
                        table.SelectedIndexsReal().SequenceEqual([Array.IndexOf(ids, b.Id) + 1]),
                    "A group move lost the subtree or selected a different group.");
            }
            table.SelectedIndexs = [1];
            CheckDirections(groups, false, false);
            table.SelectedIndexs = [3];
            CheckDirections(groups, true, true);
            Move(groups, "_moveUpButton");
            CheckGroups(parent.Id, b.Id, leaf.Id, a.Id, c.Id);
            CheckDirections(groups, false, true);
            Move(groups, "_moveToBottomButton");
            CheckGroups(parent.Id, a.Id, c.Id, b.Id, leaf.Id);
            CheckDirections(groups, true, false);
            Move(groups, "_moveToTopButton");
            CheckGroups(parent.Id, b.Id, leaf.Id, a.Id, c.Id);
            Move(groups, "_moveDownButton");
            CheckGroups(parent.Id, a.Id, b.Id, leaf.Id, c.Id);
            Require(menu.FindID("group:" + parent.Id)!.Expand && repository.Writes == 4,
                "Group moves closed the active sidebar branch or saved more than once.");
        }

        VerifyMoveLayout(main, 720, 1280);
        Field<AntdUI.Input>(main, "_searchInput").Text = "Match";
        CheckDirections(main, false, false);
        var connections = Field<AntdUI.Table>(main, "_connectionTable");
        AssertOrder(main, favorite, one, two, three);
        connections.SelectedIndexs = [1];
        CheckDirections(main, false, false);
        connections.SelectedIndexs = [2, 3];
        CheckDirections(main, false, false);
        connections.SelectedIndexs = [3];
        CheckDirections(main, true, true);
        Move(main, "_moveDownButton");
        AssertOrder(main, favorite, one, three, two);
        CheckDirections(main, true, false);
        Move(main, "_moveToTopButton");
        AssertOrder(main, favorite, two, one, three);
        CheckDirections(main, false, true);
        Move(main, "_moveToBottomButton");
        AssertOrder(main, favorite, one, three, two);
        Move(main, "_moveUpButton");
        AssertOrder(main, favorite, one, two, three);
        Require(connections.SelectedIndexsReal().SequenceEqual([3]) && repository.Writes == 8 &&
                workspace.GetConnection(hidden.Id)!.SortOrder == 0 && workspace.GetConnection(two.Id)!.GroupId == leaf.Id,
            "Moving a filtered connection affected another row, membership, selection or save count.");
    }

    private static void VerifyMoveLayout(AntdUI.Window form, int narrow, int wide)
    {
        var panel = Field<ReorderButtons>(form, "_orderButtons");
        foreach (int width in new[] { narrow, wide })
        {
            form.Size = new Size(form.LogicalToDeviceUnits(width), form.LogicalToDeviceUnits(620));
            System.Windows.Forms.Application.DoEvents();
            Require(panel.Visible && panel.Parent!.ClientRectangle.Contains(panel.Bounds) && panel.Controls.Count == 4 &&
                panel.Controls.OfType<AntdUI.Button>().All(button => panel.ClientRectangle.Contains(button.Bounds) &&
                    !string.IsNullOrEmpty(button.IconSvg) && !string.IsNullOrEmpty(button.AccessibleName) &&
                    !string.IsNullOrEmpty(button.AccessibleDescription) && string.IsNullOrEmpty(button.Text) == (width == narrow)),
                $"Invalid move toolbar at {form.Name} width {width}.");
            if (form is GroupManagerForm)
            {
                Require(panel.Parent!.Height < 2 * panel.Height, "The group toolbar reserved an empty second row.");
            }
        }
    }

    private static void CheckDirections(Control form, bool up, bool down)
    {
        var buttons = Field<ReorderButtons>(form, "_orderButtons").Controls;
        Require(buttons["_moveUpButton"]!.Enabled == up && buttons["_moveToTopButton"]!.Enabled == up &&
                buttons["_moveDownButton"]!.Enabled == down && buttons["_moveToBottomButton"]!.Enabled == down,
            $"Invalid move boundaries in {form.Name}.");
    }

    private static void Move(Control form, string name)
    {
        Control button = Field<ReorderButtons>(form, "_orderButtons").Controls[name]!;
        Require(button.Visible && button.Enabled, $"{form.Name}.{name} is unavailable.");
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, [EventArgs.Empty]);
        System.Windows.Forms.Application.DoEvents();
    }

    private static void VerifyTableOrdering()
    {
        ConnectionProfile favoriteLater = Profile("Match favorite later", 20, favorite: true);
        ConnectionProfile favoriteFirst = Profile("Match favorite first", -2, favorite: true);
        ConnectionProfile minimum = Profile("Match minimum", int.MinValue);
        ConnectionProfile alpha = Profile("Match Alpha", 5);
        ConnectionProfile beta = Profile("Match Beta", 5);
        ConnectionProfile hidden = Profile("Other connection", 0);
        ConnectionProfile maximum = Profile("Match maximum", int.MaxValue);
        using TableFixture fixture = new([maximum, beta, favoriteLater, hidden, minimum, favoriteFirst, alpha]);
        AssertOrder(fixture.Form, favoriteFirst, favoriteLater, minimum, hidden, alpha, beta, maximum);

        Invoke(fixture.Form, "SelectConnection", beta.Id);
        ConnectionProfile changed = fixture.Workspace.GetConnection(beta.Id)!;
        changed.SortOrder = -10;
        Require(fixture.Workspace.UpdateConnectionAsync(changed).GetAwaiter().GetResult(), "Updating a selected connection failed.");
        Invoke(fixture.Form, "RefreshConnectionTable");
        AssertOrder(fixture.Form, favoriteFirst, favoriteLater, minimum, beta, hidden, alpha, maximum);
        Require(((IReadOnlyList<Guid>)Invoke(fixture.Form, "GetSelectedConnectionIds")!).SequenceEqual([beta.Id]),
            "Changing sort order moved selection to another connection.");

        Field<AntdUI.Input>(fixture.Form, "_searchInput").Text = "Match";
        Invoke(fixture.Form, "RefreshConnectionTable");
        AssertOrder(fixture.Form, favoriteFirst, favoriteLater, minimum, beta, alpha, maximum);
        Require(((IReadOnlyList<Guid>)Invoke(fixture.Form, "GetSelectedConnectionIds")!).SequenceEqual([beta.Id]),
            "Filtering lost the still-visible selected connection.");
    }

    private static void VerifyLegacyOrdering()
    {
        ConnectionProfile beta = new() { Name = "Beta", Host = "legacy.invalid" };
        ConnectionProfile alpha = new() { Name = "Alpha", Host = "legacy.invalid" };
        ConnectionProfile favorite = new() { Name = "Zulu", Host = "legacy.invalid", IsFavorite = true };
        using TableFixture fixture = new([beta, alpha, favorite]);
        AssertOrder(fixture.Form, favorite, alpha, beta);
    }

    private static void VerifyEditor()
    {
        using (ConnectionEditorForm add = new(null, [], ConnectionEditorMode.Add))
        {
            AntdUI.InputNumber input = Field<AntdUI.InputNumber>(add, "_sortOrderInput");
            Require(input.Value == 0, "New connection ordering did not default to zero.");
            Field<AntdUI.Input>(add, "_nameInput").Text = "New connection";
            Field<RdpConnectionTypeOptionsPage>(add, "_rdpPage").LoadFrom(Profile("New connection", 0));
            Require(CreateResult(add).SortOrder == 0, "The new connection result did not retain the default order.");
            VerifyEditorLayout(add);
        }

        foreach (int value in new[] { -25, int.MinValue, int.MaxValue })
        {
            ConnectionProfile original = Profile("Edited connection", value);
            using ConnectionEditorForm edit = new(original, [], ConnectionEditorMode.Edit);
            AntdUI.InputNumber input = Field<AntdUI.InputNumber>(edit, "_sortOrderInput");
            Require(input.Value == value && CreateResult(edit).SortOrder == value,
                $"Opening or saving the editor changed order {value}.");
            int replacement = value == int.MaxValue ? int.MinValue : int.MaxValue;
            input.Value = replacement;
            ConnectionProfile result = CreateResult(edit);
            Require(result.SortOrder == replacement && result.Id == original.Id && original.SortOrder == value,
                "Editing the order did not preserve the new value and original connection identity.");
        }
    }

    private static void VerifyCopyUsesCurrentEditorValues()
    {
        ConnectionGroup group = new() { Name = "Original" };
        ConnectionGroup destination = new() { Name = "Destination" };
        ConnectionProfile source = Profile("Server", -25, favorite: true);
        source.GroupId = group.Id;
        source.Rdp.RedirectDrives = true;
        source.Options["extra"] = "before";

        using ConnectionEditorForm edit = new(source, [group, destination], ConnectionEditorMode.Edit);
        Field<AntdUI.Input>(edit, "_nameInput").Text = "Staging";
        Field<AntdUI.Select>(edit, "_groupSelect").SelectedValue = destination.Id;
        Field<AntdUI.InputNumber>(edit, "_sortOrderInput").Value = 12;
        Field<AntdUI.Input>(edit, "_clientOptionsInput").Text = "extra=after";
        var page = Field<RdpConnectionTypeOptionsPage>(edit, "_rdpPage");
        var endpoint = Field<ConnectionEndpointEditor>(page, "_endpoint");
        Field<AntdUI.Input>(endpoint, "_hostInput").Text = "staging.invalid";
        Field<AntdUI.Switch>(page, "_drivesSwitch").Checked = false;
        Click(edit, "_copyButton");

        ConnectionProfile copy = edit.Result ?? throw new InvalidOperationException("Copy did not return a connection.");
        Require(edit.IsCopy && edit.DialogResult == DialogResult.OK && copy.Id != Guid.Empty && copy.Id != source.Id &&
                copy.Name == "Stagingcopy" && copy.GroupId == destination.Id,
            "Copy must suffix the edited name and use the selected group with a new identity.");
        Require(copy.SortOrder == 12 && copy.IsFavorite && copy.Host == "staging.invalid" &&
                !copy.Rdp.RedirectDrives && copy.Options["extra"] == "after",
            "Copy did not use the current form, endpoint and client settings.");
        Require(source.Name == "Server" && source.GroupId == group.Id && source.SortOrder == -25 &&
                source.Host == "sort-order.invalid" && source.Rdp.RedirectDrives && source.Options["extra"] == "before",
            "Copy modified the original connection.");
    }

    private static void VerifyInvalidCopyAllowsNormalSave()
    {
        ConnectionProfile source = Profile("Server", 1);
        using ConnectionEditorForm edit = new(source, [], ConnectionEditorMode.Edit);
        var name = Field<AntdUI.Input>(edit, "_nameInput");
        name.Text = " ";
        Click(edit, "_copyButton");
        Require(name.Status == AntdUI.TType.Error && edit.DialogResult == DialogResult.None && !edit.IsCopy && edit.Result is null,
            "Invalid input must leave the editor open without confirming a copy.");

        name.Text = "Corrected";
        Click(edit, "_saveButton");
        Require(edit.DialogResult == DialogResult.OK && !edit.IsCopy && edit.Result?.Id == source.Id && edit.Result.Name == "Corrected",
            "Saving after an invalid copy should update the original identity without the copy suffix.");
    }

    private static void Click(ConnectionEditorForm edit, string button) =>
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Field<AntdUI.Button>(edit, button), [EventArgs.Empty]);

    private static void VerifyEditorLayout(ConnectionEditorForm form)
    {
        ResponsiveFieldGrid grid = Field<ResponsiveFieldGrid>(form, "_basicsGrid");
        AntdUI.InputNumber input = Field<AntdUI.InputNumber>(form, "_sortOrderInput");
        AntdUI.Label label = Field<AntdUI.Label>(form, "_sortOrderLabel");
        Require(input.Minimum == int.MinValue && input.Maximum == int.MaxValue && input.DecimalPlaces == 0,
            "The order editor cannot represent the complete integer range.");
        Require(!input.WheelModifyEnabled && !string.IsNullOrWhiteSpace(input.AccessibleName) &&
                !string.IsNullOrWhiteSpace(input.AccessibleDescription),
            "The order editor is missing its accessible explanation or permits accidental wheel changes.");

        foreach (int width in new[] { 1180, 680 })
        {
            float scale = form.DeviceDpi <= 0 ? 1F : form.DeviceDpi / 96F;
            form.ClientSize = new Size((int)Math.Round(width * scale), (int)Math.Round(760 * scale));
            LayoutTree(form);
            form.PerformLayout();
            grid.PerformLayout();
            Require(grid.ColumnCount == (width > 1000 ? 4 : 2), "The editor did not reflow between wide and narrow layouts.");
            Require(input.Parent == grid && label.Parent == grid && input.Width > 0 && input.Height > 0 &&
                    grid.ClientRectangle.Contains(input.Bounds) && !label.Bounds.IntersectsWith(input.Bounds),
                $"The order editor is clipped or overlaps its label at width {width}.");
        }
    }

    private static void LayoutTree(Control control)
    {
        control.CreateControl();
        _ = control.Handle;
        foreach (Control child in control.Controls) LayoutTree(child);
        control.PerformLayout();
    }

    private static ConnectionProfile CreateResult(ConnectionEditorForm form)
    {
        object?[] arguments = [null];
        Require((bool)Invoke(form, "TryCreateResult", arguments)!, "A valid connection was rejected by the editor.");
        return (ConnectionProfile)arguments[0]!;
    }

    private static ConnectionProfile Profile(string name, int order, bool favorite = false) =>
        new() { Name = name, Host = "sort-order.invalid", SortOrder = order, IsFavorite = favorite };

    private static void AssertOrder(MainForm form, params ConnectionProfile[] expected)
    {
        ConnectionTableRow[] rows = (ConnectionTableRow[])Field<AntdUI.Table>(form, "_connectionTable").DataSource!;
        Require(rows.Select(row => row.Id).SequenceEqual(expected.Select(profile => profile.Id)),
            "Unexpected table order: " + string.Join(", ", rows.Select(row => row.Name)));
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static object? Invoke(object target, string name, params object?[] arguments) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, arguments);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class TableFixture : IDisposable
    {
        internal MainForm Form { get; } = new();
        internal WorkspaceService Workspace { get; }

        internal TableFixture(List<ConnectionProfile> profiles)
        {
            Workspace = new WorkspaceService(new MemoryRepository(profiles));
            Workspace.InitializeAsync().GetAwaiter().GetResult();
            typeof(MainForm).GetField("_workspace", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Form, Workspace);
            typeof(MainForm).GetField("_expirationService", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Form, new ExpirationService());
            Invoke(Form, "RefreshConnectionTable");
        }

        public void Dispose() => Form.Dispose();
    }

    private sealed class MemoryRepository(List<ConnectionProfile> profiles, List<ConnectionGroup>? groups = null) : IWorkspaceRepository
    {
        internal int Writes { get; private set; }

        public Task<WorkspaceLoadResult> LoadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new WorkspaceLoadResult(new AppDataDocument { Connections = profiles, Groups = groups ?? [] }));

        public Task SaveAsync(AppDataDocument document, CancellationToken cancellationToken = default)
        {
            Writes++;
            return Task.CompletedTask;
        }
    }
}
