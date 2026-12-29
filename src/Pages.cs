using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Lounge
{
    // Pictures taken in games, newest first, for all games or one.
    class PicturesPage : Page
    {
        const double TW = 398, TH = 224, Gap = 22; const int Cols = 4, Rows = 3; const string Every = "All pictures";
        readonly TextBlock head = Ui.Head("Pictures", 50), sub = Ui.T("", 24, Ui.Dim), about = Ui.T("", 24, Ui.Body), none = Ui.T("", 28, Ui.Dim); readonly Canvas grid = new Canvas { Width = Cols * (TW + Gap) - Gap, HorizontalAlignment = HorizontalAlignment.Center };
        readonly Grid big = new Grid { Background = Brushes.Black, Visibility = Visibility.Collapsed }; readonly Image whole = new Image { Stretch = Stretch.Uniform }; readonly TextBlock name = Ui.T("", 24, Brushes.White);
        readonly List<Border> tiles = new List<Border>(); List<Shot> all = new List<Shot>(), seen = new List<Shot>(); List<string> games = new List<string>(); int filter, index, top; bool full;
        public PicturesPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(head, 236, 56, 420)); Children.Add(Ui.Place(sub, 238, 128, 420)); Children.Add(Ui.Place(grid, 0, 212)); Children.Add(Ui.Place(about, 108, 972, 0, 0, HorizontalAlignment.Left)); none.TextAlignment = TextAlignment.Center; Children.Add(Ui.Place(none, 0, 500, 0, 0, HorizontalAlignment.Center));
            name.Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 8, ShadowDepth = 0, Opacity = 1 }; big.Children.Add(whole); var foot = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(225, 0, 0, 0), 90); foot.Freeze(); big.Children.Add(new Border { Height = 190, Background = foot, VerticalAlignment = VerticalAlignment.Bottom }); big.Children.Add(Ui.Place(name, 90, 0, 0, 40, HorizontalAlignment.Left, VerticalAlignment.Bottom)); big.MouseLeftButtonUp += (s, e) => { e.Handled = true; Open(false); }; Children.Add(big);
        }
        public override string[] Hints { get { return full ? new[] { "Left+Right|Next", "Options|Options", "Back|Close" } : seen.Count == 0 ? new[] { "Back|Back" } : new[] { "Accept|Open", "Options|Options", "PrevFilter+NextFilter|Game", "Back|Back" }; } }
        public override void Reload() { }
        public override void Entered() { all = Shots.All(); games = new List<string> { Every }; games.AddRange(all.Select(s => s.Folder).Distinct()); filter = Math.Min(filter, games.Count - 1); Fill(0); Open(false); }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); Ui.SlideIn(sub, -80, 320, 160); Ui.From(grid, OpacityProperty, 0, 1, 260, 140); }
        Shot Current { get { return index < seen.Count ? seen[index] : null; } }
        void Fill(int at)
        {
            seen = filter == 0 ? all : all.Where(s => s.Folder == games[filter]).ToList(); index = Math.Max(0, Math.Min(at, seen.Count - 1)); top = 0; sub.Text = games[filter] + (seen.Count == 0 ? "" : ", " + seen.Count); none.Text = seen.Count == 0 ? "No pictures yet. In a game, press Ctrl + Shift + P, or X or P in the overlay." : ""; Draw(); Host.ShowHints();
        }
        // Only the pictures in view exist.
        void Draw()
        {
            int row = index / Cols; if (row < top) top = row; if (row >= top + Rows) top = row - Rows + 1; grid.Children.Clear(); tiles.Clear();
            for (int i = top * Cols; i < Math.Min(seen.Count, (top + Rows) * Cols); i++)
            {
                int at = i; var s = seen[i]; var t = new Border { Width = TW, Height = TH, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(3), Background = Ui.Glass, Cursor = Cursors.Hand, Tag = i }; tiles.Add(t); grid.Children.Add(Ui.At(t, i % Cols * (TW + Gap), (i / Cols - top) * (TH + Gap)));
                Images.Load(s.File, () => tiles.Contains(t), p => { if (p != null) { var b = new ImageBrush(p) { Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality); t.Background = b; } });
                t.MouseMove += (o, e) => { if (MainWindow.MouseReallyMoved && index != at) { index = at; Light(); } }; t.MouseLeftButtonUp += (o, e) => { index = at; Light(); Open(true); }; t.MouseRightButtonUp += (o, e) => { index = at; Light(); Menu(); };
            }
            Light();
        }
        void Light() { foreach (var t in tiles) { bool on = (int)t.Tag == index; t.BorderBrush = on ? Ui.Lit : Ui.Rim; t.Effect = on ? new DropShadowEffect { Color = Ui.Lime, BlurRadius = 34, ShadowDepth = 0, Opacity = .9 } : null; } var c = Current; about.Text = c == null ? "" : c.Folder + ", " + c.When.ToString("d MMMM yyyy") + ", " + c.When.ToString("t"); }
        void Open(bool on)
        {
            full = on && Current != null; big.Visibility = full ? Visibility.Visible : Visibility.Collapsed; Host.Bare(full); Host.ShowHints(); if (!full) { whole.Source = null; return; }
            var s = Current; name.Text = about.Text; try { whole.Source = MyArt.Open(s.File); } catch (Exception e) { Store.Log("Picture " + s.File + ": " + e.Message); whole.Source = null; }
        }
        void Menu() { if (Current != null) Host.PictureMenu(Current, () => { int at = index; string was = games[filter]; Entered(); filter = Math.Max(0, games.IndexOf(was)); Fill(at); }); }
        public override void Do(Act a)
        {
            if (full)
            {
                int n = index + (a == Act.Left ? -1 : a == Act.Right ? 1 : 0); if (n != index && n >= 0 && n < seen.Count) { index = n; Sound.Move(); Draw(); Open(true); }
                else if (a == Act.Options) Menu(); else if (a == Act.Back || a == Act.Accept) { Sound.Back(); Open(false); } return;
            }
            int k = index; if (a == Act.Left) k--; else if (a == Act.Right) k++; else if (a == Act.Up) k -= Cols; else if (a == Act.Down) k = seen.Count > 0 && k / Cols < (seen.Count - 1) / Cols ? Math.Min(seen.Count - 1, k + Cols) : k;
            else if (a == Act.Accept) { if (Current != null) { Sound.Ok(); Open(true); } return; } else if (a == Act.Options) { Menu(); return; } else if (a == Act.Back) { Sound.Back(); Host.Go(0); return; }
            else if ((a == Act.PrevFilter || a == Act.NextFilter || a == Act.PrevTab || a == Act.NextTab) && games.Count > 1) { filter = (filter + (a == Act.NextFilter || a == Act.NextTab ? 1 : games.Count - 1)) % games.Count; Sound.Move(); Fill(0); return; }
            if (k != index && k >= 0 && k < seen.Count) { index = k; Sound.Move(); Draw(); }
        }
    }

    // How much was played, of what, and when.
    class HistoryPage : Page
    {
        static readonly string[] Spans = { "Last 7 days", "This month", "This year", "All time" };
        readonly TextBlock head = Ui.Head("Play history", 50), words = Ui.T("", 26, Ui.Body), total = Ui.T("", 76, null, true), under = Ui.T("", 24, Ui.Dim), left1 = Ui.T("", 24, Ui.Dim), right1 = Ui.T("Most played", 24, Ui.Dim);
        readonly Canvas chart = new Canvas { Width = 860, Height = 300 }; readonly StackPanel tops = new StackPanel(), tabs = new StackPanel { Orientation = Orientation.Horizontal }; readonly Grid left, right; int span;
        public static DateTime? Today;                       // tests only
        public HistoryPage(MainWindow h) : base(h)
        {
            Children.Add(Ui.Place(head, 236, 56, 420)); Children.Add(Ui.Place(tabs, 232, 134));
            var l = new StackPanel { Margin = new Thickness(44, 34, 44, 30) }; l.Children.Add(total); l.Children.Add(under); left1.Margin = new Thickness(0, 34, 0, 18); l.Children.Add(left1); chart.HorizontalAlignment = HorizontalAlignment.Left; l.Children.Add(chart); words.TextWrapping = TextWrapping.Wrap; words.Margin = new Thickness(0, 30, 0, 0); words.LineHeight = 34; l.Children.Add(words);
            var r = new StackPanel { Margin = new Thickness(38, 34, 38, 30) }; right1.Margin = new Thickness(0, 0, 0, 16); r.Children.Add(right1); r.Children.Add(tops);
            left = Ui.Panel(l); left.Width = 950; left.Height = 726; right = Ui.Panel(r); right.Height = 726; Children.Add(Ui.Place(left, 90, 212, 0, 0, HorizontalAlignment.Left)); Children.Add(Ui.Place(right, 1064, 212, 90));
        }
        public override string[] Hints { get { return new[] { "Left+Right|Period", "Back|Back" }; } }
        public override void Reload() { if (IsVisible) Fill(); }
        public override void Entered() { Fill(); }
        public override void Arrive() { Ui.SlideIn(head, -80, 320, 120); Ui.SlideIn(tabs, -80, 320, 160); Ui.Unfold(left, 300, 100); Ui.Unfold(right, 300, 190); }
        public static string Time(long s) { long m = s / 60; return m < 60 ? m + " min" : m < 600 ? m / 60 + " h" + (m % 60 == 0 ? "" : " " + m % 60 + " min") : (m / 60).ToString("N0") + " h"; }

        class Line { public string Name; public long Seconds; }
        void Fill()
        {
            var now = Today ?? DateTime.Now; var day = now.Date; Func<Sitting, DateTime> at = s => DateTimeOffset.FromUnixTimeSeconds(s.Start).LocalDateTime;
            DateTime from = span == 0 ? day.AddDays(-6) : span == 1 ? new DateTime(day.Year, day.Month, 1) : span == 2 ? new DateTime(day.Year, 1, 1) : DateTime.MinValue; var log = History.All.Where(s => at(s) >= from && at(s) <= now).ToList();
            tabs.Children.Clear(); for (int i = 0; i < Spans.Length; i++) { int n = i; bool on = i == span; var b = new Border { Child = Ui.T(Spans[i], 21, on ? Ui.Ink : Ui.Dim, on), CornerRadius = new CornerRadius(19), Height = 38, Padding = new Thickness(18, 6, 18, 0), Background = on ? Ui.Lit : Ui.Glass, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand }; b.MouseLeftButtonUp += (o, e) => { span = n; Sound.Move(); Fill(); }; tabs.Children.Add(b); }
            chart.Children.Clear(); chart.Visibility = left1.Visibility = right1.Visibility = Visibility.Visible; tops.Children.Clear(); List<Line> games, places; long all;
            if (span == 3)
            {
                // Everything known: Steam's and Playnite's own counts, and what Lounge timed.
                var v = Host.All.Where(g => g.Minutes > 0 && (!g.State.Hidden || Store.Settings.ShowHidden)).ToList(); games = v.Select(g => new Line { Name = g.Title, Seconds = g.Minutes * 60 }).ToList(); places = v.GroupBy(g => g.Platform).Select(x => new Line { Name = x.Key, Seconds = x.Sum(g => g.Minutes * 60) }).ToList(); all = games.Sum(g => g.Seconds);
            }
            else { games = log.GroupBy(s => s.Id).Select(x => new Line { Name = x.Last().Title, Seconds = x.Sum(s => s.Seconds) }).ToList(); places = log.GroupBy(s => s.Platform).Select(x => new Line { Name = x.Key, Seconds = x.Sum(s => s.Seconds) }).ToList(); all = log.Sum(s => s.Seconds); }
            games = games.OrderByDescending(g => g.Seconds).ToList(); places = places.OrderByDescending(p => p.Seconds).ToList();
            total.Text = all == 0 ? "Nothing yet" : Time(all); under.Text = all == 0 ? "" : games.Count + (games.Count == 1 ? " game" : " games") + (span == 3 ? " played" : ", " + log.Count + (log.Count == 1 ? " sitting" : " sittings"));

            if (span == 3) { left1.Text = all == 0 ? "" : "By system"; long most = places.Count == 0 ? 1 : places[0].Seconds; for (int i = 0; i < Math.Min(6, places.Count); i++) { double y = i * 50; chart.Children.Add(Ui.At(new TextBlock { Text = places[i].Name, FontFamily = Ui.Text, FontSize = 23, Foreground = Ui.Body, Width = 220, TextTrimming = TextTrimming.CharacterEllipsis }, 0, y + 4)); double w = Math.Max(4, 500.0 * places[i].Seconds / most); chart.Children.Add(Ui.At(new Rectangle { Width = w, Height = 24, RadiusX = 4, RadiusY = 4, Fill = Ui.Lit }, 230, y + 6)); chart.Children.Add(Ui.At(Ui.T(Time(places[i].Seconds), 21, Ui.Dim), 242 + w, y + 5)); } }
            else
            {
                int n = span == 0 ? 7 : span == 1 ? DateTime.DaysInMonth(day.Year, day.Month) : 12; var sums = new long[n]; foreach (var s in log) sums[span == 2 ? at(s).Month - 1 : (at(s).Date - from).Days] += s.Seconds; long most = Math.Max(1, sums.Max()); left1.Text = all == 0 ? "" : span == 2 ? "Month by month" : "Day by day"; double step = chart.Width / n, wide = Math.Min(64, step * .72);
                if (all > 0) for (int i = 0; i < n; i++)
                    {
                        double x = i * step + (step - wide) / 2, h = sums[i] == 0 ? 3 : Math.Max(6, 214.0 * sums[i] / most); chart.Children.Add(Ui.At(new Rectangle { Width = wide, Height = h, RadiusX = Math.Min(4, h / 2), RadiusY = Math.Min(4, h / 2), Fill = sums[i] == 0 ? Ui.Hair : Ui.Lit }, x, 250 - h));
                        string word = span == 0 ? from.AddDays(i).ToString("ddd") : span == 1 ? ((i + 1) % 5 == 0 || i == 0 ? (i + 1).ToString() : "") : new DateTime(2000, i + 1, 1).ToString("MMM"); var t = Ui.T(word, 20, Ui.Dim); t.Width = 80; t.TextAlignment = TextAlignment.Center; chart.Children.Add(Ui.At(t, x + wide / 2 - 40, 260));
                        if (sums[i] > 0 && (n < 13 || sums[i] == most)) { var v = Ui.T(Time(sums[i]), 18, Ui.Body); v.Width = 120; v.TextAlignment = TextAlignment.Center; chart.Children.Add(Ui.At(v, x + wide / 2 - 60, 226 - h)); }
                    }
            }
            if (all == 0) chart.Visibility = left1.Visibility = right1.Visibility = Visibility.Collapsed;
            var top = log.OrderByDescending(s => s.Seconds).FirstOrDefault();
            words.Text = all == 0 ? (span == 3 ? "Play something, and it shows up here." : History.All.Count > 0 ? "No games were played from Lounge in this time." : "Lounge has kept a history since version 2.0. Games you start from Lounge show up here once you have played them for a minute.") : span == 3 ? "Steam and Playnite's own counts are included." : span == 2 ? Review(log, games, places, top) : "Longest sitting: " + top.Title + ", " + Time(top.Seconds) + " on " + at(top).ToString("dddd d MMMM") + ".";
            long best = games.Count == 0 ? 1 : games[0].Seconds;
            foreach (var g in games.Take(9))
            {
                var row = new Grid { Height = 71 }; var d = new DockPanel { VerticalAlignment = VerticalAlignment.Top }; var time = Ui.T(Time(g.Seconds), 22, Ui.Dim); time.Margin = new Thickness(20, 2, 0, 0); DockPanel.SetDock(time, Dock.Right); d.Children.Add(time); d.Children.Add(Ui.T(g.Name, 25)); row.Children.Add(d);
                row.Children.Add(new Border { Height = 8, CornerRadius = new CornerRadius(4), Background = Ui.Hair, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 40, 0, 0) }); row.Children.Add(new Border { Height = 8, Width = Math.Max(8, 684.0 * g.Seconds / best), CornerRadius = new CornerRadius(4), Background = Ui.Lit, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 40, 0, 0) }); tops.Children.Add(row);
            }
        }
        // The year in review, in words.
        static string Review(List<Sitting> log, List<Line> games, List<Line> places, Sitting top)
        {
            Func<Sitting, DateTime> at = s => DateTimeOffset.FromUnixTimeSeconds(s.Start).LocalDateTime; var month = log.GroupBy(s => at(s).Month).OrderByDescending(x => x.Sum(s => s.Seconds)).First().Key; var day = log.GroupBy(s => at(s).DayOfWeek).OrderByDescending(x => x.Sum(s => s.Seconds)).First().Key; var f = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat;
            int run = 0, best = 0; DateTime prev = DateTime.MinValue; foreach (var d in log.Select(s => at(s).Date).Distinct().OrderBy(d => d)) { run = d == prev.AddDays(1) ? run + 1 : 1; best = Math.Max(best, run); prev = d; }
            return "Your year: mostly " + games[0].Name + ", on " + places[0].Name + ". You played most in " + f.GetMonthName(month) + ", and on " + f.GetDayName(day) + "s. Longest sitting: " + Time(top.Seconds) + " of " + top.Title + "." + (best > 1 ? " Longest run: " + best + " days in a row." : "");
        }
        public override void Do(Act a)
        {
            if (a == Act.Left || a == Act.Right || a == Act.PrevFilter || a == Act.NextFilter || a == Act.PrevTab || a == Act.NextTab) { bool next = a == Act.Right || a == Act.NextFilter || a == Act.NextTab; span = (span + (next ? 1 : Spans.Length - 1)) % Spans.Length; Sound.Move(); Fill(); }
            else if (a == Act.Back) { Sound.Back(); Host.Go(0); }
        }
    }
}
