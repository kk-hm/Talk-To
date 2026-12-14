using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlyphPath = System.Windows.Shapes.Path;
namespace TalkTo {
class Check {
 static void TestIcons(){
  var sizes=new[]{16,20,22,24,28,32,33,36,39,40,44,48,52,55,56,60,64,66,72,80,88,96,128,256};
  var samples=new[]{16,20,22,24,32,40,48,64,96};
  IconBitmapDecoder decoder,shell;
  using(var stream=Picker.OpenResource("Talk-To.ico"))
   decoder=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
  using(var stream=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Shell.ico")))
   shell=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
  if(!decoder.Frames.Select(f=>f.PixelWidth).OrderBy(n=>n).SequenceEqual(sizes) ||
     !shell.Frames.Select(f=>f.PixelWidth).OrderBy(n=>n).SequenceEqual(sizes))
   throw new Exception("Missing resolution in application icon");
  int width=samples.Sum()+(samples.Length+1)*24;
  using(var board=new System.Drawing.Bitmap(width,244))
  using(var g=System.Drawing.Graphics.FromImage(board)){
   g.Clear(System.Drawing.Color.FromArgb(246,246,248));
   using(var dark=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(203,209,221)))
    g.FillRectangle(dark,0,122,width,122);
   int pos=24;
   foreach(int size in sizes) {
    var frame=decoder.Frames.Single(f=>f.PixelWidth==size);
    var native=shell.Frames.Single(f=>f.PixelWidth==size);
    var pixels=new byte[size*size*4];
    var other=new byte[pixels.Length];
    new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0).CopyPixels(pixels,size*4,0);
    new FormatConvertedBitmap(native,PixelFormats.Bgra32,null,0).CopyPixels(other,size*4,0);
    int centre=size/2,solid=0,margin=Math.Max(1,(int)Math.Round(size/12.0));
    for(int y=0;y<size;y++)for(int x=0;x<size;x++){
     int i=4*(y*size+x);
     if(Math.Abs(pixels[i+3]-other[i+3])>1 || Math.Abs(pixels[i+3]*pixels[i+2]-other[i+3]*other[i+2])>255)
      throw new Exception("Shell icon differs at "+size);
     if(pixels[i+3]>127)solid++;
     if(pixels[i+3]!=0 && (pixels[i]!=0 || pixels[i+1]!=0 || pixels[i+2]!=0 ||
        x<margin || y<margin || x>=size-margin || y>=size-margin || (x>=size*.68 && y>=centre)))
       throw new Exception("Windows mark has a background, rim or dot at "+size);
    }
    Func<int,int,int> alpha=(x,y)=>pixels[4*(y*size+x)+3];
    if(frame.PixelHeight!=size || solid<.20*size*size || solid>.42*size*size ||
       alpha(centre,centre)<245 || alpha(centre,margin)<245 || alpha(centre,size-1-margin)<245 ||
       alpha(size/4,margin)<240 || alpha(size*3/4,margin)<240 || alpha(size/5,size*3/4)>0)
     throw new Exception("Invalid T mark at "+size);
    if(size==256){WritePng(frame,"mark");continue;}
    using(var stream=Picker.OpenResource("Talk-To.ico"))
    using(var icon=new System.Drawing.Icon(stream,size,size))
    using(var bitmap=icon.ToBitmap()){
     if(icon.Width!=size || icon.Height!=size || bitmap.GetPixel(0,0).A!=0 ||
        bitmap.GetPixel(centre,margin).A<250 || bitmap.GetPixel(centre,centre).A!=255 || bitmap.GetPixel(centre,centre).R!=0)
       throw new Exception("Invalid native icon at "+size);
     for(int y=0;y<size;y++) for(int x=0;x<size;x++){
      var px=bitmap.GetPixel(x,y);
      int j=4*(y*size+x);
      if(Math.Abs(pixels[j+3]-px.A)>1 ||
          (px.A==255 && (px.R!=pixels[j+2] || px.G!=pixels[j+1] || px.B!=pixels[j])))
       throw new Exception("Window icon pixel mismatch at "+size+" ("+x+","+y+")");
     }
     if(samples.Contains(size)){
      g.DrawIconUnstretched(icon,new System.Drawing.Rectangle(pos,61-size/2,size,size));
      g.DrawIconUnstretched(icon,new System.Drawing.Rectangle(pos,183-size/2,size,size));
      pos+=size+24;
     }
    }
   }
   board.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"icon-check.png"),System.Drawing.Imaging.ImageFormat.Png);
   Console.WriteLine("OK: "+sizes.Length+" window and shell icon sizes");
  }
 }
 static void TestTrayIcons(Picker picker) {
  var native=(System.Drawing.Icon)typeof(Picker).GetField("trayIcon",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(picker);
  Ensure(native.Size==System.Windows.Forms.SystemInformation.SmallIconSize);
  using(var stream=Picker.OpenResource("Tray.ico"))
  using(var expected=new System.Drawing.Icon(stream,native.Size))
  using(var a=native.ToBitmap())
  using(var b=expected.ToBitmap()) {
   for(int y=0;y<a.Height;y++)for(int x=0;x<a.Width;x++)
    if(a.GetPixel(x,y)!=b.GetPixel(x,y))throw new Exception("Wrong notification icon resource");
  }
  using(var board=new System.Drawing.Bitmap(322,84))
  using(var dc=System.Drawing.Graphics.FromImage(board)){
   dc.Clear(System.Drawing.Color.FromArgb(245,245,246));
   int left=16;
   foreach(int size in new[]{16,20,24,28,32,36,40,44,48,52,56,60,64,80,96,128}){
    using(var stream=Picker.OpenResource("Tray.ico"))
    using(var icon=new System.Drawing.Icon(stream,size,size))
    using(var bitmap=icon.ToBitmap()){
     if(bitmap.Width!=size || bitmap.Height!=size)throw new Exception("Missing tray size: "+size);
     int ink=0;
     for(int y=0;y<size;y++) for(int x=0;x<size;x++){
      var c=bitmap.GetPixel(x,y);
      if(c.A>0 && (y==0 || (x>=size*.7 && y>=size*.5)))throw new Exception("Extra tray pixels at "+size);
      if(c.A>0 && (c.R!=0 || c.G!=0 || c.B!=0))throw new Exception("Non-black tray mark");
      if(c.A>127)ink++;
     }
     if(ink<.32*(size-1)*(size-1) || ink>.55*(size-1)*(size-1) || bitmap.GetPixel(size/2,1).A!=255 ||
        bitmap.GetPixel(size/2,size-1).A!=255 || bitmap.GetPixel(size/5,size*3/4).A!=0 ||
        bitmap.GetPixel(size*4/5,size/2).A!=0 || bitmap.GetPixel((int)(size*.88),(int)(size*.93)).A!=0)
       throw new Exception("Incorrect silhouette at "+size);
     if(size<=32 || size==48 || size==64){
      dc.DrawIconUnstretched(icon,new System.Drawing.Rectangle(left,42-size/2,size,size));
      left+=size+12;
     }
    }
   }
   board.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tray-check.png"),System.Drawing.Imaging.ImageFormat.Png);
  }
  Console.WriteLine("OK: 16 transparent tray sizes including "+native.Width+"px");
 }
 static void WritePng(BitmapSource image, string name) {
  var e=new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(image));
  using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png")))e.Save(f);
 }
 // The wallpaper exists only in this test. The complete window, including its
 // alpha channel, is composited at actual size, with no redrawn interface.
 static void Light(DrawingContext dc,Color tint,double x,double y,double width,double height) {
  var haze=new RadialGradientBrush(tint,Color.FromArgb(0,tint.R,tint.G,tint.B));
  dc.DrawEllipse(haze,null,new Point(x,y),width,height);
 }
 static void Showcase(BitmapSource window, string name="showcase") {
  const int margin=76;
  int width=window.PixelWidth+2*margin,height=window.PixelHeight+2*margin;
  var screen=new DrawingVisual();
  using(var dc=screen.RenderOpen()) {
   var paper=new LinearGradientBrush(Color.FromRgb(221,227,233),Color.FromRgb(242,223,208),
                                   new Point(.12,0),new Point(.81,1));
   dc.DrawRectangle(paper,null,new Rect(0,0,width,height));
   Light(dc,Color.FromRgb(249,242,231),width*.08,height*.27,width*.55,height*.74);
   Light(dc,Color.FromRgb(206,218,234),width*.72,-height*.02,width*.72,height*.5);
   Light(dc,Color.FromRgb(245,207,181),width*.41,height*.89,width*.53,height*.74);
   Light(dc,Color.FromRgb(207,200,209),width*.96,height*.62,width*.36,height*.73);
   Light(dc,Color.FromRgb(252,237,215),width*.87,height*1.08,width*.45,height*.47);
   dc.DrawImage(window,new Rect(margin,margin,window.PixelWidth,window.PixelHeight));
  }
  var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
  image.Render(screen);
  WritePng(image,name);
 }
 static void Layout(Window w) {
  FrameworkElement c=(FrameworkElement)w.Content;
  var size=new Size(w.Width,w.Height);
  c.Measure(size);c.Arrange(new Rect(size));c.UpdateLayout();
  w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));
  c.UpdateLayout();
 }
 static void Render(Window w, string file) {
  Layout(w);
  CheckVisuals((FrameworkElement)w.Content);
  var b=new RenderTargetBitmap((int)w.Width,(int)w.Height,96,96,PixelFormats.Pbgra32);
  b.Render((FrameworkElement)w.Content);
  WritePng(b,file);
  if(file=="target" || file=="editor") CheckButtonLabel(w,b,file=="target" ? "Use" : "Save");
  if(file=="target") Showcase(b);
  if(file=="target-en") {CheckButtonLabel(w,b,"Use"); Showcase(b,"showcase-en");}
  if(file=="editor-en") CheckButtonLabel(w,b,"Save");
  if(file=="preview" || file=="editor") CheckSurfaces(w,b,file=="editor");
 }
 static byte[] Sample(BitmapSource screen, Int32Rect rect) {
  var pixels=new byte[rect.Width*rect.Height*4];
  screen.CopyPixels(rect,pixels,rect.Width*4,0);
  return pixels;
 }
 static void CheckButtonLabel(Window w,BitmapSource screen,string name) {
  var root=(FrameworkElement)w.Content;
  var button=(Button)w.FindName(name);
  var pt=button.TranslatePoint(new Point(),root)+VisualTreeHelper.GetOffset(root);
  int width=(int)button.ActualWidth,height=(int)button.ActualHeight;
  var pixels=Sample(screen,new Int32Rect((int)pt.X,(int)pt.Y,width,height));
  // Measure the rendered letters, ignoring the rounded corners and border.
  double sum=0,moment=0;
  for(int y=3;y<height-3;y++) for(int x=10;x<width-10;x++) {
   int ink=pixels[(y*width+x)*4+1]-pixels[(y*width+9)*4+1];
   if(ink>15) { sum+=ink; moment+=ink*(y+.5); }
  }
  double delta=moment/sum-height/2.0;
  Console.WriteLine(name+" label offset "+delta.ToString("F2"));
  Ensure(sum>0 && Math.Abs(delta)<1);
 }
 static Rect InkBounds(FrameworkElement root, FrameworkElement control, BitmapSource screen) {
  var pt=control.TranslatePoint(new Point(),root)+VisualTreeHelper.GetOffset(root);
  var rect=new Int32Rect((int)pt.X,(int)pt.Y,(int)control.ActualWidth,(int)control.ActualHeight);
  var pixels=Sample(screen,rect);
  var box=Rect.Empty;
  for(int y=0;y<rect.Height;y++) for(int x=0;x<rect.Width;x++)
   if(pixels[4*(y*rect.Width+x)+1]>80) box.Union(new Rect(rect.X+x,rect.Y+y,1,1));
  return box;
 }
 static void CheckGrain(BitmapSource screen,Int32Rect sample,Color tone,string name) {
  var pixels=Sample(screen,sample);
  double sum=0,squares=0,count=pixels.Length/4;
  for(int i=0;i<pixels.Length;i+=4) {
   int delta=pixels[i+1]-tone.G;
   if(pixels[i+3]!=255 || pixels[i]-tone.B!=delta || pixels[i+2]-tone.R!=delta || Math.Abs(delta)>6)
    throw new Exception("Unexpected tint in "+name);
   sum+=delta; squares+=delta*delta;
  }
  double mean=sum/count,sd=Math.Sqrt(squares/count-mean*mean);
  Console.WriteLine("Grain "+name+": brightness "+(tone.G+mean).ToString("F2")+", deviation "+sd.ToString("F2"));
  Ensure(Math.Abs(mean)<.2 && sd>2.45 && sd<2.85);
 }
 static void CheckSurfaces(Window w,BitmapSource screen,bool editor) {
  var root=(FrameworkElement)w.Content;
  var shell=editor ? new Int32Rect(300,32,450,24) : new Int32Rect(155,69,450,18);
  var graphite=((SolidColorBrush)w.FindResource("Graphite")).Color;
  CheckGrain(screen,shell,graphite,"shell");
  var mark=(FrameworkElement)w.FindName("Mark");
  var point=mark.TranslatePoint(new Point(),root)+VisualTreeHelper.GetOffset(root);
  var logo=Sample(screen,new Int32Rect((int)point.X,(int)point.Y,22,22));
  int white=logo[(11*22+11)*4+1];
  // The idle toolbar shows the entire brand at 80% opacity.
  Ensure(white>200 && white<225 && logo[(5*22+6)*4+1]>200 && logo[(5*22+8)*4+1]<65 &&
         logo[(10*22+15)*4+1]<65 && logo[(17*22+16)*4+1]<65);
  for(int y=0;y<22;y++)for(int x=0;x<22;x++)
   if((x<3 || x>=19 || y<3 || y>=19 || (x>=14 && y>=11)) && Math.Abs(logo[(y*22+x)*4+1]-graphite.G)>6)
    throw new Exception("Unexpected outline in header");
  Ensure(((SolidColorBrush)((TextBlock)w.FindName("TitleLabel")).Foreground).Color==Colors.White);
  if(editor) {
   var input=(TextBox)w.FindName("TextInput");
   var start=input.TranslatePoint(new Point(34,input.ActualHeight*.55),root)+VisualTreeHelper.GetOffset(root);
   Ensure(Sample(screen,new Int32Rect((int)start.X,(int)start.Y,320,96)).All(b=>b==255));
   return;
  }
  var sheet=(Border)w.FindName("LibrarySheet");
  var grain=sheet.Background as ImageBrush;
  Ensure(grain!=null && grain.IsFrozen && grain.TileMode==TileMode.None);
  var left=(ListBox)w.FindName("Rows");
  var right=(Border)w.FindName("ReplySurface");
  // Sample the empty gutter beside the list and the area below the preview.
  foreach(var panel in new FrameworkElement[]{left,right}) {
   var start=panel.TranslatePoint(panel==left ? new Point(-6,80) : new Point(20,260),root)+VisualTreeHelper.GetOffset(root);
   CheckGrain(screen,new Int32Rect((int)start.X,(int)start.Y,panel==left ? 5 : 282,panel==left ? 385 : 30),Color.FromRgb(249,249,249),panel.Name);
  }
  var create=(Button)w.FindName("New");
  var plus=InkBounds(root,Descendant<GlyphPath>(create),screen);
  var close=InkBounds(root,Descendant<GlyphPath>((Button)w.FindName("Hide")),screen);
  var caption=InkBounds(root,Descendant<TextBlock>(create),screen);
  Console.WriteLine("Ink + "+plus+" x "+close+" text "+caption);
  Ensure(plus.Width==12 && plus.Height==12 && plus.Size==close.Size && plus.Y==close.Y);
  Ensure(Math.Abs(caption.Height-plus.Height)<=1 && Math.Abs(caption.Y-plus.Y)<=1);
 }

 static void Click(Window w,string name) {
  ((Button)w.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 static Window PickerWindow(Picker picker) {
  return (Window)typeof(Picker).GetField("win",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(picker);
 }
 static void TestFont(TextBlock message) {
  var face=new Typeface(message.FontFamily,message.FontStyle,message.FontWeight,message.FontStretch);
  GlyphTypeface glyphs;
  Ensure(face.TryGetGlyphTypeface(out glyphs));
  Console.WriteLine("Message font: "+String.Join(", ",glyphs.FamilyNames.Values.Distinct()));
  Ensure(glyphs.FamilyNames.Values.Any(name=>name.Equals("Exo 2",StringComparison.OrdinalIgnoreCase)));
  const string alphabet="АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789«»…№₽";
  foreach(var weight in new[]{FontWeights.Normal,FontWeights.Medium,FontWeights.SemiBold}) {
   var sample=new Typeface(message.FontFamily,FontStyles.Normal,weight,FontStretches.Normal);
   Ensure(sample.TryGetGlyphTypeface(out glyphs) && glyphs.Weight==weight &&
          glyphs.FontUri.Scheme=="pack" && glyphs.StyleSimulations==StyleSimulations.None);
   Ensure((alphabet+alphabet.ToLowerInvariant()).All(ch=>glyphs.CharacterToGlyphMap.ContainsKey(ch)));
  }
 }
 static void CheckTextFaces(DependencyObject node) {
  if(node is TextBlock || node is TextBox) {
   if(TextOptions.GetTextFormattingMode(node)!=TextFormattingMode.Ideal ||
      TextOptions.GetTextRenderingMode(node)!=TextRenderingMode.Grayscale)
    throw new Exception("Unexpected text rendering mode: "+node);
   int surfaces=0;
   for(var parent=node;parent!=null;parent=VisualTreeHelper.GetParent(parent)) {
    var element=parent as UIElement;
    var cache=element==null?null:element.CacheMode as BitmapCache;
    if(cache!=null && cache.RenderAtScale==2 && !cache.EnableClearType && cache.SnapsToDevicePixels) surfaces++;
   }
   if(surfaces!=1) throw new Exception("Expected a single 2x surface for "+node);
   var typeface=new Typeface(TextBlock.GetFontFamily(node),TextBlock.GetFontStyle(node),
                             TextBlock.GetFontWeight(node),TextBlock.GetFontStretch(node));
   GlyphTypeface actual;
   if(!typeface.TryGetGlyphTypeface(out actual) ||
      !actual.FamilyNames.Values.Any(n=>n.Equals("Exo 2",StringComparison.OrdinalIgnoreCase)) ||
      actual.Weight!=typeface.Weight || (actual.Weight!=FontWeights.Normal && actual.Weight!=FontWeights.Medium && actual.Weight!=FontWeights.SemiBold) ||
      !actual.CharacterToGlyphMap.ContainsKey('ё'))
    throw new Exception("Unexpected typeface for "+node+": "+typeface.FontFamily+" "+typeface.Weight);
  }
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) CheckTextFaces(VisualTreeHelper.GetChild(node,i));
 }
 static T Descendant<T>(DependencyObject source) where T:DependencyObject {
  if(source is T) return (T)source;
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(source);i++) {
   var result=Descendant<T>(VisualTreeHelper.GetChild(source,i));
   if(result!=null)return result;
  }
  return null;
 }
 static void CheckVisuals(DependencyObject node) {
  if(ToolTipService.GetToolTip(node)!=null || ToolTipService.GetShowOnDisabled(node))
   throw new Exception("Unexpected hover tip: "+node);
  var glyph=node as GlyphPath;
  if(glyph!=null && (glyph.Width!=18 || glyph.Height!=18 || glyph.Stretch!=Stretch.None ||
     glyph.StrokeThickness!=1.5 || glyph.StrokeStartLineCap!=PenLineCap.Round ||
     glyph.StrokeEndLineCap!=PenLineCap.Round || glyph.StrokeLineJoin!=PenLineJoin.Round ||
     glyph.Data==null || glyph.IsHitTestVisible))
   throw new Exception("Inconsistent line icon: "+glyph.Name);
  for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) CheckVisuals(VisualTreeHelper.GetChild(node,i));
 }
 // The preview has no HWND. Hit-test its arranged visual tree, respecting
 // local visibility and the same opt-outs used by WPF for mouse routing.
 static DependencyObject Hit(FrameworkElement root,Point point) {
  DependencyObject found=null;
  VisualTreeHelper.HitTest(root,node=>{
   var ui=node as UIElement;
   return ui!=null && (!ui.IsHitTestVisible || ui.Visibility!=Visibility.Visible)
    ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue;
  },result=>{ found=result.VisualHit; return HitTestResultBehavior.Stop; },new PointHitTestParameters(point));
  return found;
 }
 static void TestToolbar(Window w,TextBox query) {
  var root=(FrameworkElement)w.Content;
  var bar=(Border)w.FindName("SearchBar");
  var drag=(Grid)w.FindName("Heading");
  var create=(Button)w.FindName("New");
  var hide=(Button)w.FindName("Hide");
  var clear=(Button)w.FindName("Clear");
  var mark=(FrameworkElement)w.FindName("Mark");
  var plus=Descendant<GlyphPath>(create);
  CheckLayout(w,"Mark","TitleLabel","SearchBar","New","Hide","Filters","Rows");
  var tabs=(StackPanel)w.FindName("Tabs");
  var firstTab=(Button)tabs.Children[0];
  var sheet=(Border)w.FindName("LibrarySheet");
  Func<FrameworkElement,Point> origin=c=>c.TranslatePoint(new Point(0,0),root);
  Ensure(origin(mark).X==origin(sheet).X && origin(firstTab).X==origin(sheet).X);
  Ensure(origin(firstTab).Y-origin(bar).Y-bar.ActualHeight==48 &&
         origin(sheet).Y-origin(firstTab).Y-firstTab.ActualHeight==12);
  for(int i=1;i<tabs.Children.Count;i++) {
   var prev=(Button)tabs.Children[i-1];
   var next=(Button)tabs.Children[i];
   Ensure(origin(next).X-origin(prev).X-prev.ActualWidth==2 && next.Padding.Left==8 && prev.Padding.Right==8);
  }
  Func<FrameworkElement,Point> center=c=>c.TranslatePoint(new Point(c.ActualWidth/2,c.ActualHeight/2),root);
  Ensure(bar.ActualHeight==create.ActualHeight && center(bar).Y==center(create).Y && center(bar).Y==center(hide).Y);
  Ensure(create.Style==hide.Style && hide.ActualWidth==hide.ActualHeight && hide.ActualHeight==bar.ActualHeight);
  Ensure(create.Opacity==hide.Opacity && create.Opacity<.75 && bar.Opacity<.75);
  Ensure(((SolidColorBrush)bar.BorderBrush).Color.A*bar.Opacity<60 &&
         ((SolidColorBrush)create.BorderBrush).Color.A*create.Opacity<60);
  var hitArea=Descendant<Border>(hide);
  Ensure(hide.BorderThickness==new Thickness(0) && hitArea.BorderThickness==new Thickness(0) &&
         hitArea.BorderBrush==null && ((SolidColorBrush)hitArea.Background).Color.A==0);
  Ensure(Hit(root,hide.TranslatePoint(new Point(5,5),root))==hitArea);
  Ensure(((SolidColorBrush)query.Background).Color.A==0 && ((SolidColorBrush)bar.Background).Color.A==0 &&
         ((SolidColorBrush)query.CaretBrush).Color==Colors.White && ((SolidColorBrush)query.Foreground).Color==Colors.White);
  Ensure(((SolidColorBrush)plus.Stroke).Color==Colors.White && ((SolidColorBrush)bar.BorderBrush).Color.R==255);
  Ensure(origin(create).X-origin(bar).X-bar.ActualWidth==8 && origin(hide).X-origin(create).X-create.ActualWidth==8);
  Ensure(Hit(root,center(mark))==drag);
  Ensure(!drag.IsAncestorOf(bar) && !drag.IsAncestorOf(create) && !drag.IsAncestorOf(hide));
  Ensure(clear.Visibility==Visibility.Collapsed);
  query.Text="созвон"; Layout(w);
  Ensure(clear.Visibility==Visibility.Visible);
  CheckLayout(w,"Query","Clear","New","Hide");
  foreach(var control in new FrameworkElement[]{query,clear,create,hide}) {
   var target=Hit(root,center(control));
   Ensure(target!=null && (target==control || control.IsAncestorOf(target)));
  }
  foreach(var button in new[]{hide,clear}) {
   var cross=Descendant<GlyphPath>(button);
   Ensure(cross.Data==w.FindResource("CloseGlyph") && cross.Stroke.ToString()==plus.Stroke.ToString() &&
          cross.Data.Bounds==plus.Data.Bounds && cross.RenderTransform.Value.IsIdentity);
  }
  Click(w,"Clear"); Layout(w);
  Ensure(query.Text=="" && clear.Visibility==Visibility.Collapsed);
 }
 static void CheckLayout(Window w,params string[] controls) {
  var root=(FrameworkElement)w.Content;
  var rects=new Rect[controls.Length];
  for(int i=0;i<controls.Length;i++) {
   var element=(FrameworkElement)w.FindName(controls[i]);
   Rect r=element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
   if(element.Visibility!=Visibility.Visible || r.Width<=0 || r.Height<=0 ||
      r.Left<-.5 || r.Top<-.5 || r.Right>w.Width+.5 || r.Bottom>w.Height+.5)
    throw new Exception("Out of view: "+controls[i]);
   for(int j=0;j<i;j++) {
    Rect overlap=Rect.Intersect(r,rects[j]);
    if(overlap.Width>1 && overlap.Height>1)
     throw new Exception("Overlap: "+controls[i]+" and "+controls[j]);
   }
   rects[i]=r;
  }
 }
 static void TestOtherSurfaces(Picker picker) {
  var factory=typeof(Picker).GetMethod("MakeConfirmation",BindingFlags.NonPublic|BindingFlags.Instance);
  var dialog=(Window)factory.Invoke(picker,new object[]{"Закрыть без сохранения?", "Закрыть"});
  var body=(FrameworkElement)dialog.Content;
  body.Measure(new Size(dialog.Width,Double.PositiveInfinity));
  dialog.Height=body.DesiredSize.Height;
  Render(dialog,"confirmation");
  CheckTextFaces(body);
  var keep=(Button)body.FindName("Keep");
  var confirm=(Button)body.FindName("Confirm");
  Ensure(keep.IsDefault && keep.IsCancel);
  Ensure(keep.ActualWidth==confirm.ActualWidth && keep.ActualHeight==confirm.ActualHeight);
  Ensure(keep.TranslatePoint(new Point(),body).Y==confirm.TranslatePoint(new Point(),body).Y);
  using(var menu=new TrayMenu())
  using(var bitmap=new System.Drawing.Bitmap(220,32))
  using(var g=System.Drawing.Graphics.FromImage(bitmap)) {
   Ensure(!menu.ShowItemToolTips);
   var item=menu.Items.Add("Открыть шаблоны");
   item.AutoSize=false;
   item.Size=bitmap.Size;
   g.Clear(System.Drawing.Color.White);
   menu.Renderer.DrawItemText(new System.Windows.Forms.ToolStripItemTextRenderEventArgs(
      g,item,item.Text,new System.Drawing.Rectangle(12,0,202,32),System.Drawing.Color.Black,
      item.Font,System.Windows.Forms.TextFormatFlags.Left));
   bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tray-test.png"),System.Drawing.Imaging.ImageFormat.Png);
  }
 }
 static void TestPalette(Window w,ListBox rows) {
  CheckNumbers(w,Enumerable.Range(1,15).ToArray());
  var paste=(Button)w.FindName("Use");
  Ensure(!paste.IsEnabled);
  // Show the hotkey presentation as well as a normal launch, with no external target.
  try {
   paste.IsEnabled=true;
   Render(w,"target");
   CheckLayout(w,"Mark","TitleLabel","New","Hide","Query","Filters","Rows","MessageScroll","Edit","Copy","Use");
  } finally {paste.IsEnabled=false;}

  var panel=(StackPanel)w.FindName("Tabs");
  var viewer=(ScrollViewer)w.FindName("Filters");
  var next=(Button)w.FindName("MoreTabs");
  var back=(Button)w.FindName("BackTabs");
  int count=panel.Children.Count;
  Ensure(next.Visibility==Visibility.Collapsed && back.Visibility==Visibility.Collapsed);
  for(int i=1;i<=12;i++) panel.Children.Add(new Button{
   Content="Обсуждение проекта "+i,Style=(Style)w.FindResource("Category")
  });
  Layout(w);
  Ensure(viewer.ScrollableWidth>0 && next.Visibility==Visibility.Visible && next.IsEnabled && !back.IsEnabled);
  Click(w,"MoreTabs");
  Render(w,"overflow");
  Ensure(viewer.HorizontalOffset>0 && back.IsEnabled);
  CheckLayout(w,"BackTabs","Filters","MoreTabs");
  viewer.ScrollToRightEnd(); Layout(w);
  Ensure(!next.IsEnabled);
  Click(w,"BackTabs"); Layout(w);
  Ensure(next.IsEnabled);
  panel.Children.RemoveRange(count,panel.Children.Count-count);
  Layout(w);
  Ensure(next.Visibility==Visibility.Collapsed && back.Visibility==Visibility.Collapsed && viewer.HorizontalOffset==0);
 }
 static void CheckNumber(ListBoxItem row,int expected) {
  var summary=(TextBlock)row.Template.FindName("RowSummary",row);
  if(summary==null || summary.FontSize!=14 || summary.FontWeight!=FontWeights.Normal ||
     summary.ActualHeight<summary.FontSize || summary.TranslatePoint(new Point(0,summary.ActualHeight),row).Y>row.ActualHeight)
   throw new Exception("Incorrect or clipped summary in row "+expected);
  string digits=expected.ToString("D2",System.Globalization.CultureInfo.InvariantCulture);
  var label=(TextBlock)row.Template.FindName("RowNumber",row);
  if(label==null || label.Visibility!=Visibility.Visible || label.Text!=digits ||
     ((Reply)row.Tag).Number!=expected || row.Template.FindName("RowIcon",row)!=null)
   throw new Exception("Wrong row number, expected "+digits);
  var face=new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch);
  var text=new FormattedText(digits,System.Globalization.CultureInfo.InvariantCulture,
      FlowDirection.LeftToRight,face,label.FontSize,label.Foreground,1.0);
  Rect r=label.TransformToAncestor(row).TransformBounds(new Rect(label.RenderSize));
  if(r.Left<-.5 || r.Top<-.5 || r.Right>row.ActualWidth+.5 || r.Bottom>row.ActualHeight+.5 ||
     r.Width+1<text.Width || r.Height+1<text.Height)
   throw new Exception("Clipped row number "+digits+" at "+r+" for text "+text.Width+" x "+text.Height);
 }
 static void CheckNumbers(Window w,params int[] expected) {
  Layout(w);
  var rows=(ListBox)w.FindName("Rows");
  Ensure(rows.Items.Count==expected.Length);
  for(int i=0;i<expected.Length;i++) CheckNumber((ListBoxItem)rows.Items[i],expected[i]);
 }
 static string PreviewFile() {
  return Path.GetFullPath(Path.Combine(Path.GetTempPath(),"Talk-To-check-"+Guid.NewGuid().ToString("N")+".json"));
 }
 static void TestStarterReplies() {
  string file=PreviewFile();
  try {
   var store=new ReplyStore(file);
   var seed=store.Load();
   Ensure(!File.Exists(file) && seed.Count==15 && seed.Select(r=>r.Id).Distinct().Count()==15);
   Ensure(seed.All(r=>!String.IsNullOrWhiteSpace(r.Title) && !String.IsNullOrWhiteSpace(r.Body)));
   Ensure(seed.Select(r=>r.Title).Distinct().Count()==15);
   Ensure(seed.Select(r=>r.Number).SequenceEqual(Enumerable.Range(1,15)));
   using(var picker=new Picker(true,file)){
    var w=PickerWindow(picker);
    var tabs=((StackPanel)w.FindName("Tabs")).Children.Cast<Button>().ToList();
    Ensure(tabs.Select(b=>(string)b.Tag).SequenceEqual(new[]{"","Личное","Работа","Семья"}));
    int[] counts={15,5,6,4};
    for(int i=0;i<tabs.Count;i++){
     tabs[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     var visible=((ListBox)w.FindName("Rows")).Items.Cast<ListBoxItem>().Select(row=>(Reply)row.Tag).ToList();
     Ensure(visible.Count==counts[i] && visible.All(r=>i==0 || r.Group==(string)tabs[i].Tag));
    }
   }
   var own=new Reply{Title="Мой шаблон",Body="Тест",Group="Другое"};
   store.Save(new List<Reply>{own});
   var reloaded=new ReplyStore(file).Load();
   Ensure(reloaded.Count==1 && reloaded[0].Id==own.Id);
   store.Save(new List<Reply>());
   Ensure(new ReplyStore(file).Load().Count==0);
   Console.WriteLine("Starter replies OK (15 total, 5/6/4). Existing and empty libraries preserved.");
  } finally {File.Delete(file); File.Delete(file+".bak");}
 }
 static void TestShortWorkArea() {
  foreach(int height in new[]{690,671,640}) {
   using(var picker=new Picker(true,PreviewFile())) {
    var window=PickerWindow(picker);
    Picker.FitWorkArea(window,height);
    var root=(FrameworkElement)window.Content;
    var rows=(ListBox)window.FindName("Rows");
    while(rows.Items.Count>9) rows.Items.RemoveAt(rows.Items.Count-1);
    var size=new Size(window.Width,window.MaxHeight);
    root.Measure(size);
    root.Arrange(new Rect(size));
    root.UpdateLayout();
    var tab=(Button)((StackPanel)window.FindName("Tabs")).Children[0];
    var search=(Border)window.FindName("SearchBar");
    double gap=tab.TranslatePoint(new Point(),root).Y-search.TranslatePoint(new Point(0,search.ActualHeight),root).Y;
    var scroll=Descendant<ScrollViewer>(rows);
    Console.WriteLine("Work area "+height+": gap "+gap+", list viewport "+scroll.ViewportHeight);
    Ensure(gap==28+Math.Max(0,height-671));
    Ensure(scroll.ViewportHeight==490+Math.Min(0,height-671));
    Ensure((scroll.ScrollableHeight==0)==(height>=671));
   }
  }
 }
 static void TestEmptyLibrary() {
  string file=PreviewFile();
  File.WriteAllText(file,"[]");
  try {
   using(var picker=new Picker(true,file)) {
    var w=PickerWindow(picker);
    Layout(w);
    Ensure(((FrameworkElement)w.FindName("NoRows")).Visibility==Visibility.Visible &&
           ((TextBlock)w.FindName("EmptyText")).Text=="Добавьте первый шаблон" &&
           (string)((Button)w.FindName("Reset")).Content=="Создать шаблон");
    Click(w,"Reset"); Layout(w);
    Ensure(((FrameworkElement)w.FindName("Editor")).Visibility==Visibility.Visible);
   }
  } finally { File.Delete(file); }
 }
 static void TestReplyNumbers() {
  // Start with 99 legacy records. The first one deliberately contains the
  // digits 03, so a textual match precedes the exact number in library order.
  string file=PreviewFile();
  using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
  using(var writer=new StreamWriter(stream)) {
   writer.Write(@"[{""Id"":""a"",""Title"":""Отвечу позже"",""Body"":""Напишу в 03:00."",""Group"":""Личное""},
                   {""Id"":""b"",""Title"":""Ссылка на папку"",""Body"":""Пришлите ссылку."",""Group"":""Работа"",""Icon"":""clock""}");
   for(int i=3;i<=99;i++)
    writer.Write(@",{""Id"":""r"+i+@""",""Title"":""Ответ "+i+@""",""Body"":""Добрый день!"",""Group"":""Личное""}");
   writer.Write("]");
  }
  try {
   const string renamed="Ссылка на материалы";
   using(var picker=new Picker(true,file)) {
    var w=PickerWindow(picker);
    var rows=(ListBox)w.FindName("Rows");
    var name=(TextBox)w.FindName("NameInput");
    var query=(TextBox)w.FindName("Query");
    Layout(w);
    Ensure(rows.Items.Count==99);
    CheckNumber((ListBoxItem)rows.Items[0],1);
    CheckNumber((ListBoxItem)rows.Items[1],2);
    query.Text="03"; Layout(w);
    Ensure(rows.Items.Cast<ListBoxItem>().Any(item=>((Reply)item.Tag).Id=="a"));
    CheckNumber((ListBoxItem)rows.SelectedItem,3);
    query.Text="Ссылка на папку";
    CheckNumbers(w,2);
    Click(w,"Edit");
    Ensure(w.FindName("IconOptions")==null);
    name.Text=renamed;
    Click(w,"Save"); Layout(w);
    Ensure(rows.Items.Count==99 && ((Reply)((ListBoxItem)rows.SelectedItem).Tag).Icon=="clock");
    CheckNumber((ListBoxItem)rows.SelectedItem,2);
    Click(w,"New");
    name.Text="Материалы к встрече";
    ((TextBox)w.FindName("GroupInput")).Text="Работа";
    ((TextBox)w.FindName("TextInput")).Text="Пришлите, пожалуйста, материалы к встрече.";
    Click(w,"Save"); Layout(w);
    Ensure(rows.Items.Count==100 && rows.SelectedIndex==99);
    CheckNumber((ListBoxItem)rows.SelectedItem,100);
    var tabs=(StackPanel)w.FindName("Tabs");
    tabs.Children.Cast<Button>().Single(b=>(string)b.Tag=="Работа").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    CheckNumbers(w,2,100);
    Render(w,"number-100");
    query.Text="к встрече";
    CheckNumbers(w,100);
   }
   using(var reopened=new Picker(true,file)) {
    var w=PickerWindow(reopened);
    var rows=(ListBox)w.FindName("Rows");
    var query=(TextBox)w.FindName("Query");
    Layout(w);
    Ensure(rows.Items.Count==100);
    Ensure(rows.Items.Cast<ListBoxItem>().Select(row=>((Reply)row.Tag).Number).SequenceEqual(Enumerable.Range(1,100)));
    query.Text=renamed;
    CheckNumbers(w,2);
    Ensure(((Reply)((ListBoxItem)rows.SelectedItem).Tag).Icon=="clock");
    query.Text="100";
    CheckNumbers(w,100);
    query.Text="03"; Layout(w);
    CheckNumber((ListBoxItem)rows.SelectedItem,3);
   }
   // Removing a row must not shift the numbers used to find other replies.
   var store=new ReplyStore(file);
   var list=store.Load();
   list.RemoveAt(0);
   list.Add(new Reply { Title="Новый ответ", Body="Спасибо!" });
   store.Save(list);
   Ensure(store.Load().Select(r=>r.Number).SequenceEqual(Enumerable.Range(2,100)));
  } finally {
   File.Delete(file);
   File.Delete(file+".bak");
  }
 }
 static void TestClipboardDraft() {
  string file=PreviewFile();
  const string sample="Здравствуйте!\r\n\r\nСсылка на встречу 📅\r\nhttps://example.com";
  var source=new DataObject();
  source.SetText(sample,TextDataFormat.UnicodeText);
  try {
   using(var picker=new Picker(true,file)) {
    var window=PickerWindow(picker);
    var name=(TextBox)window.FindName("NameInput");
    var group=(TextBox)window.FindName("GroupInput");
    var text=(TextBox)window.FindName("TextInput");
    var error=(TextBlock)window.FindName("Error");
    Layout(window);
    Ensure(picker.BeginClipboardDraft(()=>source.GetText(TextDataFormat.UnicodeText)));
    Layout(window);
    Ensure(((TextBlock)window.FindName("TitleLabel")).Text=="Новый шаблон");
    Ensure(name.Text=="" && group.Text=="" && text.Text==sample && error.Text=="");
    Ensure(((Button)window.FindName("Delete")).Visibility==Visibility.Collapsed);
    Click(window,"Cancel");
    Ensure(!File.Exists(file) && text.Text=="");
    Ensure(picker.BeginClipboardDraft(()=>sample));
    text.Clear();
    Click(window,"Cancel");
    Ensure(!File.Exists(file) && ((FrameworkElement)window.FindName("Editor")).Visibility==Visibility.Collapsed);
    Ensure(picker.BeginClipboardDraft(()=>" \r\n"));
    Ensure(text.Text=="" && error.Text.Length>0);
    Click(window,"Cancel");
    Ensure(picker.BeginClipboardDraft(()=>{throw new System.Runtime.InteropServices.ExternalException();}));
    Ensure(text.Text=="" && error.Text.Length>0);
    Click(window,"Cancel");
    Click(window,"Edit");
    string previous=text.Text;
    Ensure(!picker.BeginClipboardDraft(()=>{throw new Exception("Read while editing");}) && text.Text==previous);
    Click(window,"Cancel");
    Click(window,"New");
    Ensure(group.Text=="Личное" && text.Text=="");
    Click(window,"Cancel");
    Ensure(picker.BeginClipboardDraft(()=>sample));
    Click(window,"Save");
    Ensure(error.Text.Length>0 && !File.Exists(file));
    name.Text="Приглашение";
    group.Text="Деловые";
    text.Text=sample+"!";
    Ensure(!picker.BeginClipboardDraft(()=>"Другой текст") && text.Text==sample+"!" &&
           name.Text=="Приглашение" && group.Text=="Деловые" && !File.Exists(file));
    Click(window,"Save");
    CheckNumbers(window,Enumerable.Range(1,16).ToArray());
    Ensure(((TextBlock)window.FindName("ReplyTitle")).Text=="Приглашение");
   }
   var saved=new ReplyStore(file).Load();
   Ensure(saved.Count==16 && saved[15].Body==sample+"!" &&
          saved[15].Title=="Приглашение" && saved[15].Group=="Деловые");
  } finally { File.Delete(file); File.Delete(file+".bak"); }
 }
 static void TestReordering() {
  string file=PreviewFile();
  try {
   Reply[] original;
   using(var picker=new Picker(true,file)) {
    var window=PickerWindow(picker);
    var rows=(ListBox)window.FindName("Rows");
    var query=(TextBox)window.FindName("Query");
    CheckNumbers(window,Enumerable.Range(1,15).ToArray());
    original=rows.Items.Cast<ListBoxItem>().Select(row=>(Reply)row.Tag).ToArray();
    Ensure(!picker.MoveReply(1,1) && !picker.MoveReply(1,2) && !picker.MoveReply(1,-1) && !File.Exists(file));
    Ensure(picker.MoveReply(0,3));
    CheckNumbers(window,Enumerable.Range(1,15).ToArray());
    Ensure(rows.SelectedIndex==2 && ((Reply)((ListBoxItem)rows.SelectedItem).Tag).Id==original[0].Id);
    query.Text="проект";
    CheckNumbers(window,2,8);
    Ensure(picker.MoveReply(1,0) && query.Text=="проект");
    CheckNumbers(window,2,8);
    Ensure(rows.SelectedIndex==0 && ((Reply)((ListBoxItem)rows.SelectedItem).Tag).Id==original[7].Id);
    query.Clear();
    var tabs=(StackPanel)window.FindName("Tabs");
    tabs.Children.Cast<Button>().Single(b=>(string)b.Tag=="Работа").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    CheckNumbers(window,1,2,4,6,7,8);
    Ensure(picker.MoveReply(0,3));
    CheckNumbers(window,1,2,4,6,7,8);
    using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None))
     Ensure(!picker.MoveReply(2,0));
    Ensure(((Reply)((ListBoxItem)rows.Items[2]).Tag).Id==original[1].Id);
    CheckNumbers(window,1,2,4,6,7,8);
   }
   var saved=new ReplyStore(file).Load();
   var indexes=new[]{7,3,0,1,4,5,6,2,8,9,10,11,12,13,14};
   Ensure(saved.Select(r=>r.Number).SequenceEqual(Enumerable.Range(1,15)));
   Ensure(saved.Select(r=>r.Id).SequenceEqual(indexes.Select(i=>original[i].Id)));
   Ensure(saved.All(r=>original.Any(o=>o.Id==r.Id && o.Title==r.Title && o.Body==r.Body && o.Group==r.Group && o.Code==r.Code)));
   using(var picker=new Picker(true,file)) {
    var window=PickerWindow(picker);
    ((TextBox)window.FindName("Query")).Text="08";
    CheckNumbers(window,8);
    Ensure(((TextBlock)window.FindName("ReplyTitle")).Text==original[2].Title);
   }
  } finally { File.Delete(file); File.Delete(file+".bak"); }
 }
 static void TestLongReply(Window w,ListBox rows,TextBox query,TextBlock message) {
  // Only modify a preview model, never a saved template.
  string firstMessage=message.Text;
  query.Text="Ссылка на материалы";
  Ensure(rows.Items.Count==1 && rows.SelectedItem!=null);
  var reply=(Reply)((ListBoxItem)rows.SelectedItem).Tag;
  string original=reply.Body;
  var scroll=(ScrollViewer)w.FindName("MessageScroll");
  try {
   reply.Body="Добрый день! Спасибо за подробное описание задачи.\r\n\r\n"+
    "Для начала пришлите ссылку на текущую версию проекта. Если к ней нужен доступ, откройте его для просмотра.\r\n\r\n"+
    "Полезно сразу приложить несколько материалов.\r\n"+
    "1. Макеты или фотографии в исходном качестве.\r\n"+
    "2. Текст, который уже согласован.\r\n"+
    "3. Пример оформления, которое вам нравится.\r\n\r\n"+
    "Подскажите, когда нужен первый вариант и кто будет собирать комментарии команды? "+
    "По возможности оставляйте их в одном документе. Так ни одна правка не потеряется.\r\n\r\n"+
    "Если какого-то файла пока нет, можно отправить остальное сейчас. "+
    "Посмотрю, с чего получится начать, и предложу порядок работы.\r\n\r\n"+
    "Спасибо!";
   query.Text="комментарии команды";
   Ensure(rows.Items.Count==1 && message.Text==reply.Body);
   Render(w,"long");
   CheckLayout(w,"MessageScroll","Edit","Copy","Use");
   Ensure(scroll.ScrollableHeight>0 && scroll.ScrollableWidth<1);
   scroll.ScrollToEnd(); Layout(w);
   Ensure(scroll.VerticalOffset>0 && scroll.ScrollableHeight-scroll.VerticalOffset<1);
  } finally {
   reply.Body=original;
   query.Clear();
  }
  Layout(w);
  Ensure(rows.Items.Count==15 && message.Text==firstMessage && scroll.VerticalOffset==0);
 }
 static void TestLanguages() {
  string file=PreviewFile(), pref=file+".language";
  var auto=LanguageMode.Auto;
  var ru=LanguageMode.Russian;
  var en=LanguageMode.English;
  try {
   foreach(string tag in new[]{"ru-RU","ru-KZ","en-US","de-DE","fr-FR","uk-UA"}) {
    var culture=new System.Globalization.CultureInfo(tag);
    Ensure(Ui.Resolve(auto,culture)==tag.StartsWith("ru") && Ui.Resolve(ru,culture) && !Ui.Resolve(en,culture));
   }
   Ensure(Ui.Read(pref)==auto);
   File.WriteAllText(pref,"invalid");
   Ensure(Ui.Read(pref)==auto);
   Ui.Select(ru);
   using(var picker=new Picker(true,file))
   using(var menu=new TrayMenu(()=>{},picker.ChangeLanguage,()=>{})) {
    var options=(System.Windows.Forms.ToolStripMenuItem)menu.Items[1];
    var choices=options.DropDownItems.Cast<System.Windows.Forms.ToolStripMenuItem>().ToArray();
    Ensure(options.Text=="Язык" && choices.Length==3 && choices[1].Checked);
    var w=PickerWindow(picker);
    var list=(ListBox)w.FindName("Rows");
    var title=(TextBlock)w.FindName("ReplyTitle");
    var tabs=(StackPanel)w.FindName("Tabs");
    var paste=(Button)w.FindName("Use");
    var query=(TextBox)w.FindName("Query");
    list.SelectedIndex=2;
    choices[2].PerformClick();
    Layout(w);
    Ensure(!Ui.Russian && Ui.Read(pref)==en && !File.Exists(file));
    Ensure(options.Text=="Language" && menu.Items[0].Text=="Open templates" && menu.Items[2].Text=="Exit");
    Ensure(choices[2].Checked && !choices[1].Checked && !choices[0].Checked && choices[0].Text=="Automatic");
    Ensure(list.SelectedIndex==2 && title.Text=="Project details" && (string)paste.Content=="Paste");
    Ensure(((TextBlock)w.FindName("Hint")).Text=="Search by number, title, or text");
    Ensure(System.Windows.Automation.AutomationProperties.GetName(query)==((TextBlock)w.FindName("Hint")).Text);
    Ensure(tabs.Children.Cast<Button>().Select(b=>((TextBlock)b.Content).Text).SequenceEqual(new[]{"All","Personal","Work","Family"}));
    var demo=list.Items.Cast<ListBoxItem>().Select(row=>(Reply)row.Tag).ToList();
    Ensure(demo.Count==15 && demo.GroupBy(x=>x.Group).Select(g=>g.Count()).SequenceEqual(new[]{5,6,4}));
    Ensure(demo.All(x=>(x.Body+x.Title+x.Group).All(c=>c<'А' || c>'я')));
    CheckNumbers(w,Enumerable.Range(1,15).ToArray());
    CheckTextFaces((FrameworkElement)w.Content);
    paste.IsEnabled=true;
    Render(w,"target-en");
    paste.IsEnabled=false;
    TestToolbar(w,query);
    query.Text="03"; Ensure(list.SelectedIndex==0 && title.Text=="Project details");
    query.Clear();
    ((Button)tabs.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    choices[1].PerformClick();
    Ensure(list.Items.Count==6 && ((TextBlock)w.FindName("GroupLabel")).Text=="Работа");
    choices[2].PerformClick();
    query.Text="zzzzzz";
    Ensure(list.Items.Count==0 && (string)((Button)w.FindName("Reset")).Content=="Show all");
    Click(w,"Reset");
    list.SelectedIndex=2;
    Click(w,"Edit");
    Render(w,"editor-en");
    var name=(TextBox)w.FindName("NameInput");
    var group=(TextBox)w.FindName("GroupInput");
    var text=(TextBox)w.FindName("TextInput");
    var heading=(TextBlock)w.FindName("TitleLabel");
    Ensure(heading.Text=="Edit template" && group.Text=="Work");
    Ensure(((TextBlock)w.FindName("Counter")).Text.EndsWith(" characters"));
    CheckLayout(w,"NameInput","GroupInput","TextInput","Save","Cancel","Delete");
    choices[1].PerformClick();
    Ensure(heading.Text=="Изменить шаблон" && name.Text=="Обсуждение проекта");
    text.Text+="!";
    string draft=text.Text;
    choices[2].PerformClick();
    Ensure(heading.Text=="Edit template" && name.Text=="Обсуждение проекта" && text.Text==draft);
    choices[1].PerformClick();
    text.Text=draft.Substring(0,draft.Length-1);
    Click(w,"Cancel");
    Ensure(((Grid)w.FindName("Editor")).Visibility==Visibility.Collapsed);
    Ensure(picker.BeginClipboardDraft(()=>"Draft / Черновик"));
    name.Text="Новый"; group.Text="Моё";
    choices[2].PerformClick();
    Ensure(heading.Text=="New template" && name.Text=="Новый" && group.Text=="Моё" && text.Text=="Draft / Черновик");
    Ensure(!File.Exists(file));
    Click(w,"Save");
    Ensure(File.Exists(file) && list.Items.Count==16);
    var before=File.ReadAllBytes(file);
    choices[1].PerformClick();
    Ensure((string)paste.Content=="Вставить" && title.Text=="Новый");
    Ensure(list.Items.Count==16 && ((Reply)((ListBoxItem)list.Items[0]).Tag).Title=="Talk later");
    Ensure(File.ReadAllBytes(file).SequenceEqual(before) && !File.Exists(file+".bak"));
    choices[0].PerformClick();
    Ensure(Ui.Read(pref)==auto && Ui.Mode==auto && choices[0].Checked);
    choices[2].PerformClick();
   }
   Ui.Select(ru);
   Ui.Select(Ui.Read(pref));
   using(var picker=new Picker(true,file)) {
    var w=PickerWindow(picker);
    Ensure((string)((Button)w.FindName("Use")).Content=="Paste");
    Ensure(((ListBox)w.FindName("Rows")).Items.Count==16);
    Click(w,"New");
    Ensure(((TextBox)w.FindName("GroupInput")).Text=="Personal");
    Click(w,"Save");
    Ensure(((TextBlock)w.FindName("Error")).Text=="Enter a title.");
    var factory=typeof(Picker).GetMethod("MakeConfirmation",BindingFlags.NonPublic|BindingFlags.Instance);
    var dialog=(Window)factory.Invoke(picker,new object[]{"Close without saving?","Close"});
    var body=(FrameworkElement)dialog.Content;
    Ensure((string)((Button)body.FindName("Keep")).Content=="Cancel");
    body.Measure(new Size(dialog.Width,Double.PositiveInfinity));
    dialog.Height=body.DesiredSize.Height;
    Render(dialog,"confirmation-en");
   }
   var saved=File.ReadAllBytes(file);
   File.Copy(file,file+".bak");
   File.WriteAllText(file,"broken");
   using(var picker=new Picker(true,file)) {
    picker.ChangeLanguage(ru);
    Ensure(((ListBox)PickerWindow(picker).FindName("Rows")).Items.Count==16);
    Ensure(File.ReadAllText(file)=="broken" && File.ReadAllBytes(file+".bak").SequenceEqual(saved));
   }
   File.WriteAllText(file,"[]");
   using(var picker=new Picker(true,file)) {
    picker.ChangeLanguage(en);
    var window=PickerWindow(picker);
    Ensure(((ListBox)window.FindName("Rows")).Items.Count==0 && File.ReadAllText(file)=="[]");
    Ensure(((TextBlock)window.FindName("EmptyText")).Text=="Add your first template");
    using(File.Open(pref,FileMode.Open,FileAccess.Read,FileShare.None))
     picker.ChangeLanguage(ru);
    Ensure(!Ui.Russian && Ui.Read(pref)==en && File.ReadAllText(file)=="[]");
   }
   Console.WriteLine("Automatic language, live menu, translations, draft, preference and library checks OK.");
  } finally {
   Ui.Select(ru);
   File.Delete(pref); File.Delete(file); File.Delete(file+".bak");
  }
 }
 static int n; static void Ensure(bool check) {Console.WriteLine("check "+(++n)+" = "+check);if(!check)throw new Exception("Test failed");}
 [STAThread] public static int Main(){
 try{
  var app=new Application();
  Ui.Select(LanguageMode.Russian);
  Ensure(Library.FilePath==Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Data","replies.json"));
  TestIcons();
  using(var p=new Picker(true,PreviewFile())){
   Window w=PickerWindow(p);
   TestTrayIcons(p);
   var row=(ListBox)w.FindName("Rows");
   var query=(TextBox)w.FindName("Query");
   var message=(TextBlock)w.FindName("Message");
   Ensure(w.Title=="Talk-To" && ((TextBlock)w.FindName("TitleLabel")).Text==w.Title);
   Ensure(message.FontSize==17 && ((TextBox)w.FindName("TextInput")).FontSize==message.FontSize);
   Ensure(message.FontWeight==FontWeights.Normal && ((TextBox)w.FindName("TextInput")).FontWeight==message.FontWeight);
   Ensure(w.Width==898 && w.Height==691);
   Ensure(w.FindName("ShortcutBadge")==null && w.FindName("Shortcut")==null);
   Ensure(((Button)w.FindName("Use")).ToolTip==null);
   Console.WriteLine("initial " +row.Items.Count+" message["+message.Text+"]"); Ensure(row.Items.Count==15 && message.Text.StartsWith("Сейчас"));
   Render(w,"preview");

   TestToolbar(w,query);
   CheckTextFaces((FrameworkElement)w.Content);
   TestOtherSurfaces(p);
   var scroll=Descendant<ScrollViewer>(row);
   Ensure(scroll.ScrollableHeight>0);
   while(row.Items.Count>9) row.Items.RemoveAt(row.Items.Count-1);
   Layout(w);
   Console.WriteLine("Nine replies: content "+scroll.ExtentHeight+", viewport "+scroll.ViewportHeight);
   Ensure(scroll.ScrollableHeight==0);
   row.Items.Add(new ListBoxItem());
   Layout(w);
   Ensure(scroll.ScrollableHeight>0);
   query.Text="проект";
   query.Clear();
   Layout(w);
   TestFont(message);
   TestPalette(w,row);
   CheckLayout(w,"Rows","MessageScroll","Copy","Edit","Use");
   query.Text="созвон";CheckNumbers(w,2);
   query.Text="Счёт на оплату";Ensure(row.Items.Count==0);
   Render(w,"empty");
   Ensure(((FrameworkElement)w.FindName("NoRows")).Visibility==Visibility.Visible);
   Ensure(Descendant<GlyphPath>((Border)w.FindName("NoRows"))==null &&
          Descendant<GlyphPath>((Border)w.FindName("SearchBar"))!=null);
   Ensure(((TextBlock)w.FindName("EmptyText")).Text=="Показать все шаблоны?" &&
          (string)((Button)w.FindName("Reset")).Content=="Показать все");
   Ensure(!((Button)w.FindName("Edit")).IsEnabled && !((Button)w.FindName("Copy")).IsEnabled && !row.IsTabStop);
   CheckLayout(w,"EmptyText","Reset");
   Click(w,"Reset");Ensure(row.Items.Count==15 && query.Text=="");
   Ensure(((Button)w.FindName("Edit")).IsEnabled && ((Button)w.FindName("Copy")).IsEnabled && row.IsTabStop);
   Ensure(((FrameworkElement)w.FindName("NoRows")).Visibility==Visibility.Collapsed);
   var tabs=(StackPanel)w.FindName("Tabs");
   ((Button)tabs.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   query.Text="Ссылка на материалы"; Layout(w);
   Ensure(row.Items.Count==0);
   Click(w,"Reset"); Layout(w);
   Ensure(row.Items.Count==15 && query.Text=="" &&
          ((Button)tabs.Children[0]).Style==w.FindResource("ActiveCategory"));
   TestLongReply(w,row,query,message);
   ((Button)((StackPanel)w.FindName("Tabs")).Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   CheckNumbers(w,1,5,9,10,11);
   row.SelectedIndex=3;
   Render(w,"filter");
   Ensure(message.Text.Contains("как дела?"));
   row.SelectedIndex=0;
   Click(w,"Edit");
   Ensure(((TextBox)w.FindName("NameInput")).Text=="Отвечу позже");
   Render(w,"editor");
   Ensure(((Border)w.FindName("SearchBar")).Visibility==Visibility.Collapsed);
   CheckLayout(w,"Mark","TitleLabel","Hide","NameInput");
   CheckTextFaces((FrameworkElement)w.Content);
   Ensure(w.FindName("IconOptions")==null);
   CheckLayout(w,"NameInput","GroupInput","TextInput","Save","Cancel","Delete");
   Click(w,"Cancel");
   Ensure(((FrameworkElement)w.FindName("Editor")).Visibility==Visibility.Collapsed);
   Layout(w);
   Ensure(((Border)w.FindName("SearchBar")).Visibility==Visibility.Visible);
   Ensure(((TextBlock)w.FindName("TitleLabel")).Text==w.Title);
   Click(w,"New");
   Ensure(((TextBox)w.FindName("NameInput")).Text=="");
   var name=(TextBox)w.FindName("NameInput");
   var error=(TextBlock)w.FindName("Error");
   var body=(TextBox)w.FindName("TextInput");
   Ensure(String.IsNullOrWhiteSpace(body.Text));
   // Both attempts must be rejected before persistence or a confirmation dialog.
   Click(w,"Save");
   Render(w,"validation-title");
   Ensure(((Border)w.FindName("SearchBar")).Visibility==Visibility.Collapsed);
   Ensure(!String.IsNullOrWhiteSpace(error.Text));
   CheckLayout(w,"Error","Save","Cancel");
   string firstError=error.Text;
   name.Text="Уточнить задачу";
   Click(w,"Save");
   Render(w,"validation-body");
   Ensure(!String.IsNullOrWhiteSpace(error.Text) && error.Text!=firstError);
   CheckLayout(w,"Error","Save","Cancel");
   name.Clear();
   Click(w,"Cancel");
   Ensure(((FrameworkElement)w.FindName("Main")).Visibility==Visibility.Visible);
  }
  TestStarterReplies();
  TestShortWorkArea();
  TestEmptyLibrary();
  TestReplyNumbers();
  TestReordering();
  TestClipboardDraft();
  TestLanguages();
  Console.WriteLine("OK");
  return 0;
 } catch(Exception ex) {Console.WriteLine(ex.ToString());return 2;}
 }
}}
