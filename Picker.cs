public partial class Desk
{
    void PickPage()
    {
        var tiles = new WrapPanel();
        var panel = new DockPanel
        {
            Margin = new Thickness(14)
        };
        var footer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        DockPanel.SetDock(footer, Dock.Bottom);
        panel.Children.Add(footer);
        panel.Children.Add(new ScrollViewer { Content = tiles, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var dialog = new Window
        {
            Title = "选择预览页",
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Width = 805,
            Height = 578,
            Content = panel,
            Background = Background
        };
        int start = (draft.Page - 1) / 9 * 9;
        void Fill()
        {
            tiles.Children.Clear();
            footer.Children.Clear();
            for (int i = start + 1; i <= Math.Min(draft.Count, start + 9); i++)
            {
                int n = i;
                var stack = new StackPanel();
                stack.Children.Add(new Image { Source = draft.Thumb(n), Width = 217, Height = 112 });
                stack.Children.Add(new TextBlock { Text = $"第 {n} 页", HorizontalAlignment = HorizontalAlignment.Center });
                var b = new Button
                {
                    Content = stack,
                    Padding = new Thickness(9),
                    Margin = new Thickness(4),
                    BorderBrush = n == draft.Page ? Brushes.RoyalBlue : Brushes.Transparent
                };
                b.Click += (_, _) =>
                {
                    Page(n);
                    dialog.Close();
                };
                tiles.Children.Add(b);
            }

            Tool(footer, "上一组", () =>
            {
                start -= 9;
                Fill();
            }).IsEnabled = start > 0;
            footer.Children.Add(new TextBlock { Text = $"  {start + 1} – {Math.Min(start + 9, draft.Count)} / {draft.Count}  ", VerticalAlignment = VerticalAlignment.Center });
            Tool(footer, "下一组", () =>
            {
                start += 9;
                Fill();
            }).IsEnabled = start + 9 < draft.Count;
        }

        Fill();
        dialog.ShowDialog();
    }
}
