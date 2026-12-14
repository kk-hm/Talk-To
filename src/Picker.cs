using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Talk-To")]
[assembly: AssemblyProduct("Talk-To")]
[assembly: AssemblyDescription("Talk-To")]
[assembly: AssemblyVersion("1.7.0.0")]
namespace TalkTo
{
    internal sealed partial class Picker : IDisposable
    {
        private readonly Window win;
        private readonly TextBox query, title, group, text;
        private readonly ListBox rows;
        private readonly ReplyStore previewStore;
        private readonly WindowBridge bridge;
        private Forms.NotifyIcon tray;
        private System.Drawing.Icon trayIcon;
        private List<Reply> items;
        private Reply editing;
        private string category = "";
        private bool busy, inEditor, exiting;
        private readonly Style categoryStyle, activeCategoryStyle;
        private T At<T>(string name) where T : class { return (T)win.FindName(name); }
        private TextBlock Label(string name) { return At<TextBlock>(name); }
        private Button Btn(string name) { return At<Button>(name); }
        private Reply Selected { get { return rows.SelectedItem == null ? null : ((ListBoxItem)rows.SelectedItem).Tag as Reply; } }
        private static Visibility Vis(bool yes) { return yes ? Visibility.Visible : Visibility.Collapsed; }
        private readonly DispatcherTimer feedback = new DispatcherTimer {Interval=TimeSpan.FromSeconds(1.6)};
        private void Status(string value)
        {
            feedback.Stop();
            Label("Status").Text=value;
            Toggle("Status", !String.IsNullOrEmpty(value));
            if (value==Ui.Text("Скопировано","Copied")) feedback.Start();
        }
        private void Toggle(string name, bool on) { At<FrameworkElement>(name).Visibility = Vis(on); }
        private void Click(string name, Action action) { Btn(name).Click += (o,e) => { if (!busy) action(); }; }
        private static string Normalize(string s) { return s.ToLowerInvariant().Replace('ё','е'); }
        private static string SingleLine(string s) { return s.Replace("\r","").Replace("\n"," ").Replace("\t"," "); }

        // Use the same physical-pixel noise on both surfaces. Only their
        // palettes differ. The image covers the whole window without tiling.
        private static void ApplyGrain(Window window,DpiScale dpi)
        {
            int width=(int)Math.Ceiling(window.Width*dpi.DpiScaleX);
            int height=(int)Math.Ceiling(window.Height*dpi.DpiScaleY);
            var pixels=new byte[width*height];
            new Random(917).NextBytes(pixels);
            Func<Color,ImageBrush> paper=tone=>{
                var colors=new Color[256];
                for(int i=0;i<colors.Length;i++) {
                    int delta=(int)Math.Round(6*((i&15)-(i>>4))/15.0);
                    colors[i]=Color.FromRgb((byte)(tone.R+delta),(byte)(tone.G+delta),(byte)(tone.B+delta));
                }
                var source=BitmapSource.Create(width,height,96,96,PixelFormats.Indexed8,
                                               new BitmapPalette(colors),pixels,width);
                source.Freeze();
                var brush=new ImageBrush(source) {
                    TileMode=TileMode.None, ViewportUnits=BrushMappingMode.Absolute,
                    Viewport=new Rect(0,0,width/dpi.DpiScaleX,height/dpi.DpiScaleY)
                };
                brush.Freeze();
                return brush;
            };
            var shell=(Border)window.FindName("Shell");
            var sheet=(Border)window.FindName("LibrarySheet");
            shell.Background=paper(((SolidColorBrush)window.FindResource("Graphite")).Color);
            sheet.Background=paper(Color.FromRgb(249,249,249));
        }

        // On short screens spend the extra space above the tabs first.
        internal static void FitWorkArea(Window window,double height)
        {
            window.MaxHeight=height;
            if(height>=window.Height) return;
            var main=(Grid)window.FindName("Main");
            var margin=main.Margin;
            margin.Top=Math.Max(0,margin.Top-(window.Height-height));
            main.Margin=margin;
        }

        internal static Stream OpenResource(string name)
        {
            var output = new MemoryStream();
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream(name + ".gz"))
            using (var packed = new GZipStream(input, CompressionMode.Decompress))
                packed.CopyTo(output);
            output.Position = 0;
            return output;
        }

        internal Picker(bool preview = false, string previewFile = null)
        {
            using (var stream = OpenResource("Window.xaml"))
                win = (Window)XamlReader.Load(stream);
            Ui.Apply(win);
            categoryStyle = (Style)win.FindResource("Category");
            activeCategoryStyle = (Style)win.FindResource("ActiveCategory");
            if (preview)
                previewStore = new ReplyStore(previewFile ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "preview-seed.json"));
            else
                FitWorkArea(win,SystemParameters.WorkArea.Height);
            items = previewStore == null ? Library.Load() : previewStore.Load();
            feedback.Tick += (o,e) => Status("");
            rows = At<ListBox>("Rows");
            query = At<TextBox>("Query");
            title = At<TextBox>("NameInput");
            group = At<TextBox>("GroupInput");
            text = At<TextBox>("TextInput");
            // A BitmapFrame keeps its decoder, so WPF can select native small
            // and large window icons from the same set used by the shell.
            IconBitmapDecoder icons;
            using (var stream = OpenResource("Talk-To.ico"))
                icons = new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            win.Icon = icons.Frames[0];
            IconBitmapDecoder glyphs;
            using (var stream = OpenResource("Glyph.ico"))
                glyphs = new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            var mark=At<FrameworkElement>("BrandGlyph");
            Action<DpiScale> setScale=dpi=>{
                int pixels=(int)Math.Round(mark.Width*dpi.DpiScaleX,MidpointRounding.AwayFromZero);
                var frame=glyphs.Frames.OrderBy(f=>Math.Abs(f.PixelWidth-pixels)).First();
                mark.OpacityMask=new ImageBrush(frame);
                ApplyGrain(win,dpi);
            };
            setScale(VisualTreeHelper.GetDpi(win));
            win.DpiChanged+=(sender,e)=>setScale(e.NewDpi);
            using (var stream = OpenResource("Tray.ico"))
                trayIcon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
            if (!preview)
            {
                bridge = new WindowBridge(win, Hotkey, ClipboardHotkey);
                var menu = new TrayMenu(OpenLibrary, ChangeLanguage, Exit);
                tray = new Forms.NotifyIcon { Icon=trayIcon, ContextMenuStrip=menu, Visible=true };
                tray.MouseClick += (s,e) => { if (e.Button == Forms.MouseButtons.Left) OpenLibrary(); };
            }
            At<Grid>("Heading").MouseLeftButtonDown += (o,e) => {
                if (e.LeftButton == MouseButtonState.Pressed) win.DragMove();
            };
            query.TextChanged += (o,e) => Refresh(null);
            At<Border>("SearchBar").MouseLeftButtonDown += (o,e) => query.Focus();
            rows.SelectionChanged += (o,e) => UpdatePreview();
            rows.PreviewTextInput += (o,e) => {
                if (!String.IsNullOrEmpty(e.Text) && !Char.IsControl(e.Text[0])) {
                    query.Focus(); query.SelectedText=e.Text; query.CaretIndex=query.Text.Length;
                    e.Handled=true;
                }
            };
            EnableReordering();
            text.TextChanged += (o,e) => UpdateCounter();
            var filters = At<ScrollViewer>("Filters");
            filters.PreviewMouseWheel += (s,e) => { filters.ScrollToHorizontalOffset(filters.HorizontalOffset - e.Delta); e.Handled=true; };
            filters.ScrollChanged += (s,e) => {
                bool overflow = filters.ExtentWidth > ((Grid)filters.Parent).ActualWidth + .5;
                Toggle("BackTabs",overflow);
                Toggle("MoreTabs",overflow);
                Btn("BackTabs").IsEnabled = filters.HorizontalOffset > .5;
                Btn("MoreTabs").IsEnabled = filters.HorizontalOffset < filters.ScrollableWidth - .5;
                FadeEdges(filters,true);
            };
            var messageScroll = At<ScrollViewer>("MessageScroll");
            messageScroll.ScrollChanged += (s,e) => FadeEdges(messageScroll,false);
            Click("BackTabs",()=>filters.ScrollToHorizontalOffset(filters.HorizontalOffset-filters.ViewportWidth*.7));
            Click("MoreTabs",()=>filters.ScrollToHorizontalOffset(filters.HorizontalOffset+filters.ViewportWidth*.7));
            Click("Clear",()=>{query.Clear();query.Focus();});
            Click("Reset",()=>{if(items.Count == 0) Edit(null); else Reset();});
            Click("Use",()=>Use(false));
            Click("Copy",()=>Use(true));
            Click("New",()=>Edit(null));
            Click("Edit",()=>{if (Selected != null) Edit(Selected);});
            Click("Hide",Dismiss);
            Click("Save",Save);
            Click("Cancel",Cancel);
            Click("Delete",Delete);
            win.PreviewKeyDown += KeyDown;
            win.Closing += (o,e) => { if (!exiting) { e.Cancel = true; Dismiss(); } };

            Reset();
        }

        // A soft edge indicates that another tab or line continues beyond the viewport.
        private static void FadeEdges(ScrollViewer view,bool horizontal)
        {
            double offset = horizontal ? view.HorizontalOffset : view.VerticalOffset;
            double limit = horizontal ? view.ScrollableWidth : view.ScrollableHeight;
            if (limit <= .5) {view.OpacityMask=null; return;}
            var from = offset > .5 ? Colors.Transparent : Colors.Black;
            var to = offset < limit-.5 ? Colors.Transparent : Colors.Black;
            var current = view.OpacityMask as LinearGradientBrush;
            if (current!=null && current.GradientStops[0].Color==from && current.GradientStops[3].Color==to) return;
            double edge = horizontal ? .045 : .075;
            var mask = new LinearGradientBrush {
                StartPoint=new Point(0,0), EndPoint=horizontal ? new Point(1,0) : new Point(0,1)
            };
            mask.GradientStops.Add(new GradientStop(from,0));
            mask.GradientStops.Add(new GradientStop(Colors.Black,edge));
            mask.GradientStops.Add(new GradientStop(Colors.Black,1-edge));
            mask.GradientStops.Add(new GradientStop(to,1));
            mask.Freeze();
            view.OpacityMask=mask;
        }
        private void BuildTabs()
        {
            var panel = At<StackPanel>("Tabs");
            panel.Children.Clear();
            var options = new List<string> {""};
            options.AddRange(items.Select(x=>x.Group).Where(g=>!String.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase));
            if (!options.Contains(category)) category="";
            foreach (var option in options)
            {
                string key = option;
                string name = option == "" ? Ui.Text("Все","All") : option;
                var b = new Button { Content = new TextBlock {Text=name, TextTrimming=TextTrimming.CharacterEllipsis, MaxWidth=164},
                    Tag=key };
                System.Windows.Automation.AutomationProperties.SetName(b,name);
                b.Click += (o,e) => {
                    category = key;
                    HighlightTabs();
                    Refresh(null);
                    query.Focus();
                    b.BringIntoView();
                };
                panel.Children.Add(b);
            }
            HighlightTabs();
        }
        private void HighlightTabs()
        {
            foreach (Button b in At<StackPanel>("Tabs").Children)
            {
                b.Style = (string)b.Tag == category ? activeCategoryStyle : categoryStyle;
            }
        }
        private void Reset(string id=null)
        {
            category="";
            query.Clear();
            BuildTabs();
            At<ScrollViewer>("Filters").ScrollToLeftEnd();
            Refresh(id);
            query.Focus();
        }
        private sealed class ReplyRow
        {
            public string Title { get; private set; }
            public string Summary { get; private set; }
            public string Number { get; private set; }
            internal ReplyRow(Reply entry)
            {
                Title=SingleLine(entry.Title);
                Summary=SingleLine(entry.Body);
                Number=entry.DisplayNumber;
            }
        }
        private void Refresh(string keep)
        {
            CancelDrag();
            Toggle("Hint",query.Text.Length == 0);
            Toggle("Clear",query.Text.Length > 0);
            string[] words = Normalize(query.Text).Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);

            rows.Items.Clear();
            int select=0;
            foreach (Reply item in items)
            {
                if (category!="" && !String.Equals(category,item.Group,StringComparison.OrdinalIgnoreCase)) continue;
                if (words.Length>0)
                {
                    string full=Normalize(item.Title + " " + item.Group + " " + item.Body + " " + item.Code);
                    if (!words.All(w=>w==item.DisplayNumber || full.Contains(w))) continue;
                }
                var entry=new ListBoxItem{Content=new ReplyRow(item),Tag=item};
                System.Windows.Automation.AutomationProperties.SetName(entry,item.DisplayNumber+" "+item.Title);
                if (item.Id==keep || (keep==null && words.Length==1 && words[0]==item.DisplayNumber))
                    select=rows.Items.Count;
                rows.Items.Add(entry);
            }
            if (rows.Items.Count>0) {rows.SelectedIndex=select; rows.ScrollIntoView(rows.SelectedItem);}
            Label("EmptyText").Text = items.Count == 0 ? Ui.Text("Добавьте первый шаблон","Add your first template") : Ui.Text("Показать все шаблоны?","Show all templates?");
            Btn("Reset").Content = items.Count == 0 ? Ui.Text("Создать шаблон","Create template") : Ui.Text("Показать все","Show all");
            UpdatePreview();
        }
        private void UpdatePasteAvailability()
        {
            var button=Btn("Use");
            bool enabled=Selected!=null && bridge!=null && bridge.HasTarget;
            if (button.IsEnabled!=enabled) button.IsEnabled=enabled;
        }
        internal void CheckPasteTarget()
        {
            // Reuse the existing wake-up while picking a reply. Do not refresh
            // the preview here: it would reset scrolling and feedback.
            if (win.IsVisible && !busy && !inEditor && bridge!=null && bridge.HasCapturedTarget)
                UpdatePasteAvailability();
        }
        private void UpdatePreview()
        {
            var r=Selected;
            Toggle("NoRows",r==null);
            rows.IsTabStop=r!=null;
            Btn("Edit").IsEnabled=r!=null;
            Btn("Copy").IsEnabled=r!=null;
            UpdatePasteAvailability();

            if (r!=null)
            {
                Label("GroupLabel").Text=r.Group;
                Label("ReplyTitle").Text=r.Title;
                Label("Message").Text=r.Body;
                At<ScrollViewer>("MessageScroll").ScrollToHome();
            }
            Status(bridge==null ? "" :
                bridge.Shortcut=="" ? Ui.Text("Сочетания для открытия списка заняты.","All shortcuts for opening the list are in use.") :
                bridge.Shortcut!="Alt + 1" ? Ui.Text("Основная комбинация занята. Используйте ","Alt + 1 is in use. Try ") + bridge.Shortcut + "." :
                !bridge.ClipboardHotkeyRegistered ? Ui.Text("Не удалось назначить Alt + 2.","Couldn't register Alt + 2.") : "");
        }
        private async void Use(bool copy)
        {
            Reply r=Selected;
            if (busy || r==null || inEditor) return;
            busy=true;
            try
            {
                // Enter and double-click still copy in the standalone library.
                // Losing a captured window must not silently overwrite the clipboard.
                if (copy || bridge==null || !bridge.HasCapturedTarget)
                {
                    bool ok=await WindowBridge.CopyAsync(r.Body);
                    Status(ok ? Ui.Text("Скопировано","Copied") : Ui.Text("Буфер занят. Попробуйте ещё раз.","Clipboard busy. Try again."));
                    return;
                }
                if (!bridge.HasTarget) { UpdatePasteAvailability(); return; }
                var error = await bridge.PasteAsync(r.Body);
                if (error!=null)
                {
                    bridge.ClearTarget();
                    if (!win.IsVisible) win.Show();
                    win.Activate();
                    UpdatePreview();
                    Status(error);
                }
            }
            catch(Exception ex)
            {
                if (!win.IsVisible) win.Show();
                Status(ex.Message);
            }
            finally {busy=false;}
        }
        private bool Commit(List<Reply> updated)
        {
            try
            {
                if (previewStore == null) Library.Save(updated);
                else previewStore.Save(updated);
                items=updated;
                return true;
            }
            catch (Exception ex) { if(inEditor) Label("Error").Text=ex.Message; else Status(ex.Message); return false; }
        }
        internal static string LanguagePath
        {
            get { return Path.Combine(Path.GetDirectoryName(Library.FilePath),"language.txt"); }
        }

        private bool defaultGroup;
        private string initialTitle, initialGroup, initialBody;
        private void UpdateCounter()
        {
            Label("Counter").Text=text.Text.Length+Ui.Text(" симв.",text.Text.Length==1 ? " character" : " characters");
        }

        private void UpdateEditorLabels()
        {
            UpdateCounter();
            Label("TitleLabel").Text=editing==null ? (string)win.FindResource("UiNew") : Ui.Text("Изменить шаблон","Edit template");
        }

        internal void ChangeLanguage(LanguageMode mode)
        {
            if (exiting || busy || !win.IsEnabled || Ui.Mode == mode) return;
            string path=previewStore==null ? LanguagePath : previewStore.FilePath+".language";
            try { Ui.Save(path,mode); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                string error=Ui.Text("Не удалось сохранить язык. Проверьте доступ к папке Data.",
                                     "Couldn't save the language. Check write access to the Data folder.");
                if (inEditor) Label("Error").Text=error;
                else Status(error);
                if (!win.IsVisible && previewStore==null)
                    MessageBox.Show(error,"Talk-To",MessageBoxButton.OK,MessageBoxImage.Warning);
                return;
            }
            bool wasRussian=Ui.Russian;
            Ui.Select(mode);
            if (wasRussian==Ui.Russian) return;
            CancelDrag();
            var selected=Selected;
            string previousCategory=category;
            Ui.Apply(win);
            // Only untouched, in-memory examples follow the display language.
            // Keep the original objects, selection, and ids, even inside the editor.
            bool demo=previewStore==null ? Library.UsingExamples : previewStore.UsingExamples;
            if (demo)
            {
                var translated=ReplyStore.Examples();
                for(int i=0;i<items.Count;i++)
                {
                    if (items[i].Group==previousCategory) category=translated[i].Group;
                    items[i].Group=translated[i].Group;
                    items[i].Title=translated[i].Title;
                    items[i].Body=translated[i].Body;
                }
            }
            if (inEditor)
            {
                bool pristine=title.Text==initialTitle && group.Text==initialGroup && text.Text==initialBody;
                if (pristine && demo && editing!=null)
                {
                    title.Text=initialTitle=editing.Title;
                    group.Text=initialGroup=editing.Group;
                    text.Text=initialBody=editing.Body;
                }
                else if (editing==null && group.Text==initialGroup)
                {
                    if (defaultGroup) group.Text=initialGroup=Ui.Text("Личное","Personal");
                    else if (demo && previousCategory!="" && group.Text==previousCategory)
                        group.Text=initialGroup=category;
                }
                UpdateEditorLabels();
                Label("Error").Text="";
            }
            BuildTabs();
            Refresh(selected==null ? null : selected.Id);
        }

        private void ClipboardHotkey()
        {
            if (busy || exiting || !win.IsEnabled) return;
            bool created=BeginClipboardDraft(Clipboard.GetText);
            Show();
            if (created) Keyboard.Focus(title);
        }
        internal bool BeginClipboardDraft(Func<string> readText)
        {
            // Returning to an open editor must never replace unsaved changes.
            if (inEditor || busy) return false;
            CancelDrag();
            if (bridge!=null) bridge.ClearTarget();
            string body=null;
            try { body=readText(); }
            catch (System.Runtime.InteropServices.ExternalException) { }
            catch (InvalidOperationException) { }
            Edit(null,String.IsNullOrWhiteSpace(body) ? "" : body);
            if (body==null) Label("Error").Text=Ui.Text("Не удалось прочитать буфер обмена.","Couldn't read the clipboard.");
            else if (String.IsNullOrWhiteSpace(body)) Label("Error").Text=Ui.Text("В буфере обмена нет текста.","There's no text on the clipboard.");
            return true;
        }
        private void Edit(Reply r,string clipboardText=null)
        {
            editing=r;
            inEditor=true;
            title.Text = r==null ? "" : r.Title;
            defaultGroup = r==null && clipboardText==null && category=="";
            group.Text = r!=null ? r.Group : clipboardText!=null ? "" : (category!="" ? category : Ui.Text("Личное","Personal"));
            text.Text = r==null ? (clipboardText ?? "") : r.Body;
            initialTitle=title.Text; initialGroup=group.Text; initialBody=text.Text;
            Label("Error").Text="";
            UpdateEditorLabels();
            Toggle("Delete",r!=null); Toggle("Editor",true); Toggle("Main",false); Toggle("New",false);
            title.Focus(); title.SelectAll();
        }
        private void Finish()
        {
            inEditor=false;
            editing=null;
            Toggle("Editor",false); Toggle("Main",true); Toggle("New",true);
            initialTitle=initialGroup=initialBody=null;
            title.Text=group.Text=text.Text="";
            Label("TitleLabel").Text="Talk-To";
            query.Focus();
        }
        private void Save()
        {
            if (String.IsNullOrWhiteSpace(title.Text)) {Label("Error").Text=Ui.Text("Введите название.","Enter a title.");title.Focus();return;}
            if (String.IsNullOrWhiteSpace(text.Text)) {Label("Error").Text=Ui.Text("Введите текст сообщения.","Enter a message.");text.Focus();return;}
            var r=new Reply{ Title=title.Text.Trim(), Body=text.Text.TrimEnd('\r','\n'),
                Group=String.IsNullOrWhiteSpace(group.Text)?Ui.Text("Без категории","Uncategorized"):group.Text.Trim() };
            var updated=items.ToList();
            if (editing==null) updated.Add(r);
            else
            {
                r.Id=editing.Id;
                r.Code=editing.Code;
                r.Number=editing.Number;
                r.Icon=editing.Icon;
                r.LastUsed=editing.LastUsed;
                updated[updated.IndexOf(editing)]=r;
            }
            if (!Commit(updated)) return;
            Finish();
            Reset(r.Id);
        }
        private Window MakeConfirmation(string question, string action)
        {
            var body = (FrameworkElement)((DataTemplate)win.FindResource("Confirmation")).LoadContent();
            var dialog = new Window {
                Title="Talk-To", Width=358, SizeToContent=SizeToContent.Height, Content=body,
                WindowStyle=WindowStyle.None, ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
                AllowsTransparency=true, Background=Brushes.Transparent, FontFamily=win.FontFamily, FontWeight=win.FontWeight,
                WindowStartupLocation=WindowStartupLocation.CenterOwner
            };
            TextOptions.SetTextFormattingMode(dialog,TextOptions.GetTextFormattingMode(win));
            TextOptions.SetTextRenderingMode(dialog,TextOptions.GetTextRenderingMode(win));
            dialog.UseLayoutRounding=win.UseLayoutRounding;
            body.Effect = new System.Windows.Media.Effects.DropShadowEffect {
                BlurRadius=16, ShadowDepth=3, Direction=270, Opacity=.18
            };
            ((TextBlock)body.FindName("Question")).Text=question;
            var accept=(Button)body.FindName("Confirm");
            accept.Content=action;
            accept.Click += (o,e) => dialog.DialogResult=true;
            var cancel=(Button)body.FindName("Keep");
            cancel.Content=win.FindResource("UiCancel");
            cancel.Click += (o,e) => dialog.DialogResult=false;
            dialog.Loaded += (o,e) => cancel.Focus();
            return dialog;
        }
        private bool Confirm(string question,string action)
        {
            var dialog=MakeConfirmation(question,action);
            dialog.Owner=win;
            return dialog.ShowDialog()==true;
        }
        private bool CanDiscard()
        {
            if(!inEditor || (title.Text==initialTitle && group.Text==initialGroup && text.Text==initialBody)) return true;
            if (editing==null && String.IsNullOrWhiteSpace(title.Text) &&
                String.IsNullOrWhiteSpace(group.Text) && String.IsNullOrWhiteSpace(text.Text)) return true;
            return Confirm(Ui.Text("Закрыть без сохранения?", "Close without saving?"), Ui.Text("Закрыть","Close"));
        }
        private void Cancel() { if(CanDiscard()) {Finish();UpdatePreview();} }
        private void Delete()
        {
            if(editing==null || !Confirm(String.Format(Ui.Text("Удалить шаблон «{0}»?", "Delete template “{0}”?"), initialTitle),
                                         Ui.Text("Удалить","Delete"))) return;
            var updated=items.ToList(); updated.Remove(editing);
            if(!Commit(updated)) return;
            Finish();Reset();
        }
        private void KeyDown(object sender,KeyEventArgs e)
        {
            if (dragRow!=null) {
                if (e.Key==Key.Escape) CancelDrag();
                e.Handled=true;
                return;
            }
            if (busy) {e.Handled=true; return;}
            bool ctrl=Keyboard.Modifiers==ModifierKeys.Control;
            if(e.Key==Key.Escape) { e.Handled=true; if(inEditor) Cancel(); else Dismiss(); return; }
            if(inEditor) {if(ctrl && e.Key==Key.S){e.Handled=true;Save();} return;}
            if(ctrl && e.Key==Key.N){e.Handled=true; Edit(null);return;}
            if(ctrl && e.Key==Key.F){e.Handled=true;query.Focus();query.SelectAll();return;}
            if(e.Key==Key.F2 && Selected!=null){e.Handled=true;Edit(Selected);return;}
            if(e.Key==Key.PageDown || e.Key==Key.PageUp) {
                e.Handled=true;
                var scroll=At<ScrollViewer>("MessageScroll");
                if(e.Key==Key.PageDown) scroll.PageDown(); else scroll.PageUp();
                return;
            }
            if(e.Key==Key.Down || e.Key==Key.Up)
            {
                e.Handled=true;
                if(rows.Items.Count>0) {
                    rows.SelectedIndex=Math.Max(0,Math.Min(rows.Items.Count-1,rows.SelectedIndex+(e.Key==Key.Down?1:-1)));
                    rows.ScrollIntoView(rows.SelectedItem);
                }
                query.Focus();
                return;
            }
            if(e.Key==Key.Enter && !(Keyboard.FocusedElement is Button)) { e.Handled=true; if(!e.IsRepeat) Use(ctrl); }
        }
        private void Dismiss()
        {
            if(busy) return;
            CancelDrag();
            if(inEditor) { Cancel(); return; }
            if(bridge!=null) bridge.ClearTarget();
            win.Hide();
        }
        private void Hotkey(bool wasForeground)
        {
            if(busy) return;
            if(win.IsVisible && wasForeground && !inEditor) {Dismiss();return;}
            Show();
        }
        internal void OpenLibrary()
        {
            if(busy || !win.IsEnabled) return;
            if(bridge!=null) bridge.ClearTarget();
            Show();
        }
        private void Show()
        {
            if(!inEditor) Reset();
            if(!win.IsVisible) win.Show();
            win.Activate();
            if(!inEditor) {query.Focus();Keyboard.Focus(query);}
        }
        private void Exit()
        {
            if (busy || !win.IsEnabled || !CanDiscard()) return;
            exiting=true;
            win.Close();
            Application.Current.Shutdown();
        }
        public void Dispose()
        {
            CancelDrag();
            feedback.Stop();
            if(tray!=null) {tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();}
            if(trayIcon!=null) trayIcon.Dispose();
            if(bridge!=null) bridge.Dispose();
        }
    }

    internal static class Program
    {
        // Keep this stable and in sync with System.AppUserModel.ID on the Start shortcut.
        internal const string AppId = "TalkTo.Desktop.Palette";
        [System.Runtime.InteropServices.DllImport("shell32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode,ExactSpelling=true)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [STAThread]
        public static void Main()
        {
            bool first;
            using (var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Otvet.Palette.32D8DC02",out first))
            {
                if (!first) {signal.Set();return;}
                try
                {
                    SetCurrentProcessExplicitAppUserModelID(AppId);
                    Ui.Select(Ui.Read(Picker.LanguagePath));
                    var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                    using (var picker=new Picker())
                    {
                        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(280)};
                        timer.Tick+=(o,e)=>{
                            if(signal.WaitOne(0)) picker.OpenLibrary();
                            else picker.CheckPasteTarget();
                        };
                        timer.Start();
                        picker.OpenLibrary();
                        app.Run();
                        timer.Stop();
                    }
                }
                catch(Exception ex) {MessageBox.Show(ex.GetBaseException().Message,"Talk-To",MessageBoxButton.OK,MessageBoxImage.Error);}
            }
        }
    }
}
