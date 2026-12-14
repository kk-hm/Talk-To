// All surfaces use a transparent T. Each raster is drawn on its own pixel grid.
using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Collections.Generic;
static class MakeIcon {
 static readonly Geometry Quote=Geometry.Parse(
   "M0,0 H20 V16.8 C20,26.8 12,34.4 0,35.6 V27.1 C5.3,25.9 8.3,22.3 8.6,17 H0 Z");
 enum Surface { Windows, Header, Tray }
 static void DrawMark(DrawingContext dc,int n,Surface surface) {
   // Leave a little clear space at all four edges of the Windows icon.
   int pad=surface==Surface.Windows ? Math.Max(1,(int)Math.Round(n/12.0)) : 0;
   int inset=surface==Surface.Tray?1:0;
   double top=pad+inset, bottom=n-pad;
   double left=pad+Math.Round((n-2*pad)*4.0/75),right=n-left-inset;
   double x=Math.Round(left+(right-left)*24.9/67);
   double stem=Math.Round(left+(right-left)*44.6/67);
   double quoteEnd=x-Math.Max(1,Math.Round((bottom-top)*5.1/75));
   double bar=top+Math.Round((bottom-top)*17.0/75);
   var quote=Quote.Clone();
   quote.Transform=new MatrixTransform((quoteEnd-left)/20,0,0,(bottom-top)/75,left,top);
   dc.DrawGeometry(Brushes.White,null,quote);
   var letter=new StreamGeometry();
   using(var g=letter.Open()){
     g.BeginFigure(new Point(x,top),true,true);
     g.PolyLineTo(new[]{new Point(right,top),new Point(right,bar),
       new Point(stem,bar),new Point(stem,bottom),new Point(x,bottom)},false,false);
   }
   dc.DrawGeometry(Brushes.White,null,letter);
 }
 static BitmapSource Render(int size,Surface surface){
   int zoom=Math.Max(4,Math.Min(48,2048/size));
   var visual=new DrawingVisual();
   using(DrawingContext dc=visual.RenderOpen()){
     dc.PushTransform(new ScaleTransform(zoom,zoom));
     DrawMark(dc,size,surface);
     dc.Pop();
   }
   int side=size*zoom;
   var canvas=new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);
   canvas.Render(visual);
   var src=new byte[side*side*4];canvas.CopyPixels(src,side*4,0);
   var pixels=new byte[size*size*4];
   // RGB stays black. Only the alpha channel carries the mark.
   int area=zoom*zoom;
   for(int y=0;y<size;y++)for(int x=0;x<size;x++){
     int p=4*(y*size+x);
     int coverage=0;
     for(int j=0;j<zoom;j++){
       int offset=((y*zoom+j)*side+x*zoom)*4+3;
       for(int i=0;i<zoom;i++,offset+=4)coverage+=src[offset];
     }
     pixels[p+3]=(byte)((coverage+area/2)/area);
   }
   return BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4);
 }
 static byte[] Png(BitmapSource image){
   var e=new PngBitmapEncoder();e.Frames.Add(BitmapFrame.Create(image));
   using(var m=new MemoryStream()){e.Save(m);return m.ToArray();}
 }
 static byte[] Dib(BitmapSource image,int n) {
   using(var m=new MemoryStream())using(var w=new BinaryWriter(m)){
     var px=new byte[n*n*4];image.CopyPixels(px,n*4,0);
     w.Write(40);w.Write(n);w.Write(n*2);w.Write((short)1);w.Write((short)32);
     w.Write(0);w.Write(n*n*4);for(int i=0;i<4;i++)w.Write(0);
     for(int y=n-1;y>=0;y--)w.Write(px,y*n*4,n*4);
     int mask=(n+31)/32*4;
     for(int y=n-1;y>=0;y--){
       var a=new byte[mask];for(int x=0;x<n;x++) if(px[(y*n+x)*4+3]==0) a[x/8]|=(byte)(128>>(x%8));
       w.Write(a);
     }
     return m.ToArray();
   }
 }
 static void WriteSet(string file,SortedDictionary<int,BitmapSource> images,bool shell=false){
   var blobs=new List<byte[]>();int pos=6+images.Count*16;
   using(var f=new BinaryWriter(File.Create(file))){
     f.Write((short)0);f.Write((short)1);f.Write((short)images.Count);
     foreach(var pair in images){
       int size=pair.Key;
       var data=size==256 || (shell && size>32)?Png(pair.Value):Dib(pair.Value,size);
       blobs.Add(data);
       f.Write((byte)size);f.Write((byte)size);f.Write((short)0);f.Write((short)1);f.Write((short)32);f.Write(data.Length);f.Write(pos);pos+=data.Length;
     }
     foreach(var blob in blobs)f.Write(blob);
   }
 }
 [STAThread] public static void Main(){
   var images=new SortedDictionary<int,BitmapSource>();
   foreach(int size in new[]{16,20,22,24,28,32,33,36,39,40,44,48,52,55,56,60,64,66,72,80,88,96,128,256})
     images.Add(size,Render(size,Surface.Windows));
   WriteSet("Talk-To.ico",images);WriteSet("Shell.ico",images,true);
   images.Clear();
   var glyphSizes=new[]{16,20,24,28,32,36,40,44,48,52,56,60,64,80,96,128};
   foreach(int size in glyphSizes) images.Add(size,Render(size,Surface.Header));
   WriteSet("Glyph.ico",images);
   images.Clear();
   foreach(int size in glyphSizes) images.Add(size,Render(size,Surface.Tray));
   WriteSet("Tray.ico",images);
 }
}
