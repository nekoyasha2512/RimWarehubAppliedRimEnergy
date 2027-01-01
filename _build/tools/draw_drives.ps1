param([string]$Out)
# 畫驅動陣列與儲存單元（2027-01-01 的新外觀）。由 draw_textures.ps1 呼叫
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Imaging;using System.IO;
public static class D{
 static Graphics g;static Bitmap b;static string o;
 static readonly string[] Sizes={"8x","16x","32x","64x","128x","256x"};
 // 容量色：不用紅黃綠，免得和狀態燈混淆
 static readonly Color[] Tier={X("A9B4C8"),X("4FD6DC"),X("4E93FF"),X("9B66FF"),X("F05CD8"),X("FFF0FF")};
 static Color X(string h,int a=255){int v=Convert.ToInt32(h,16);return Color.FromArgb(a,v>>16&255,v>>8&255,v&255);}
 static Color M(Color a,Color c,float t){return Color.FromArgb(a.A,(int)(a.R+(c.R-a.R)*t),(int)(a.G+(c.G-a.G)*t),(int)(a.B+(c.B-a.B)*t));}
 static void Begin(int w,int h){b=new Bitmap(w,h,PixelFormat.Format32bppArgb);g=Graphics.FromImage(b);g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;}
 static void End(string n){g.Dispose();string dir=n.Contains("_Slot_")?"/Buildings/DriveArray/Slot/":n.StartsWith("REDrive")?"/Buildings/DriveArray/":"/Things/StorageUnit/";b.Save(o+dir+n+".png",ImageFormat.Png);b.Dispose();}
 static void F(float x,float y,float w,float h,Color c){using(var q=new SolidBrush(c))g.FillRectangle(q,x,y,w,h);}
 static void V(float x,float y,float w,float h,Color c,Color d){using(var q=new LinearGradientBrush(new RectangleF(x,y-1,w,h+2),c,d,90f))g.FillRectangle(q,x,y,w,h);}
 static GraphicsPath R(float x,float y,float w,float h,float r){var p=new GraphicsPath();p.AddArc(x,y,2*r,2*r,180,90);p.AddArc(x+w-2*r,y,2*r,2*r,270,90);p.AddArc(x+w-2*r,y+h-2*r,2*r,2*r,0,90);p.AddArc(x,y+h-2*r,2*r,2*r,90,90);p.CloseFigure();return p;}
 static void RF(float x,float y,float w,float h,float r,Color c){using(var p=R(x,y,w,h,r))using(var q=new SolidBrush(c))g.FillPath(q,p);}
 static void RV(float x,float y,float w,float h,float r,Color c,Color d){using(var p=R(x,y,w,h,r))using(var q=new LinearGradientBrush(new RectangleF(x,y-1,w,h+2),c,d,90f))g.FillPath(q,p);}
 static void P(Color c,params float[] v){var p=new PointF[v.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(v[2*i],v[2*i+1]);using(var q=new SolidBrush(c))g.FillPolygon(q,p);}
 static readonly Color Ink=X("16111E");
 // 晶柱：上下尖的六角柱，由下往上亮到容量等級
 static void Rod(float x,float y,float w,float h,int s){float t=w*.55f,m=x+w/2;float[] v={m,y,x+w,y+t,x+w,y+h-t,m,y+h,x,y+h-t,x,y+t};Color c=Tier[s];
  P(X("2B2340"),v);var st=g.Save();using(var p=new GraphicsPath()){var q=new PointF[6];for(int i=0;i<6;i++)q[i]=new PointF(v[2*i],v[2*i+1]);p.AddPolygon(q);g.SetClip(p);}
  F(x,y,w*.4f,h,X("3A3056"));float f=h*(s+2)/7f;V(x,y+h-f,w,f,M(c,Color.White,.35f),M(c,X("2A1A50"),.25f));F(x,y+h-f,w*.38f,f,Color.FromArgb(95,255,255,255));F(x+w*.72f,y+h-f,w*.3f,f,Color.FromArgb(70,30,10,60));if(s<5)F(x,y+h-f,w,Math.Max(1,h/28f),Color.White);
  g.Restore(st);}
 static void Face(float x,float y,float w,float h,int s){float k=w/26f;Color c=Tier[s];
  RF(x,y,w,h,3*k,Ink);RV(x+1.5f*k,y+1.5f*k,w-3*k,h-3*k,2*k,X("8A7AAE"),X("463A62"));RV(x+3*k,y+3*k,w-6*k,h-6*k,1.5f*k,X("6A5B8E"),X("3E3358"));
  RF(x+5*k,y+5*k,w-10*k,6*k,1.5f*k,Ink);RF(x+6*k,y+6*k,w-12*k,4*k,1*k,c);
  RF(x+4.5f*k,y+13.5f*k,w-9*k,46*k,2*k,Ink);RF(x+5.5f*k,y+14.5f*k,w-11*k,44*k,1.5f*k,X("1A1428"));Rod(x+7*k,y+16*k,w-14*k,41*k,s);
  RF(x+6*k,y+63*k,w-12*k,8*k,2*k,Ink);RF(x+7*k,y+64*k,w-14*k,3*k,1*k,X("B9A8DC"));}
 static void Array(){foreach(string face in new[]{"south","north","east"}){Begin(256,128);
   RF(2,2,252,124,9,Ink);RV(5,5,246,118,7,X("57496F"),X("2B2439"));
   RV(5,5,246,12,6,X("8474A8"),X("5B4D78"));F(8,16,240,2,Ink);
   // 上緣能量條與中央晶體
   RF(14,8,98,5,2,Ink);RF(144,8,98,5,2,Ink);V(16,9,94,3,X("E6CCFF"),X("A878F0"));V(146,9,94,3,X("E6CCFF"),X("A878F0"));
   P(Ink,128,2,142,10.5f,128,19,114,10.5f);P(X("C79BFF"),128,5,138,10.5f,128,16,118,10.5f);P(X("F4E6FF"),128,5,133,10,128,12,122,10);
   for(int i=0;i<8;i++){float x=10+30*i;RF(x-1.5f,18.5f,29,80,3,X("1B1526"));RF(x,20,26,77,2.5f,X("0E0B14"));V(x+1,21,24,16,X("050408"),X("0E0B14"));
    F(x+3,26,2,66,X("2E2740"));F(x+21,26,2,66,X("2E2740"));RF(x+8,33,10,50,2,X("2A2338"));RF(x+9.5f,34.5f,7,47,1.5f,X("08060C"));for(int j=0;j<9;j++)F(x+10.5f,37+j*5,5,2.4f,X("C9A548"));
    RF(x+7.5f,98.5f,11,11,2.5f,X("16111E"));RF(x+9,100,8,8,1.5f,X("2A2536"));}
   F(8,112,240,1.5f,X("171220"));for(int i=0;i<18;i++)F(20+i*12.2f,116,8,3,X(face=="north"?"0F0C16":"1D1828"));
   if(face=="east")b.RotateFlip(RotateFlipType.Rotate270FlipNone);End("REDriveArray_"+face);}
  for(int s=0;s<6;s++){Begin(26,77);Face(0,0,26,77,s);End("REDriveArray_Slot_"+Sizes[s]);}}
 static void Units(){for(int s=0;s<6;s++){Begin(128,128);
   P(Color.FromArgb(75,0,0,0),30,118,78,118,112,96,96,88,60,96);
   float x=26,y=26,w=52,h=88,dx=24,dy=-15; // 立起來的卡匣，正面和插在櫃子裡時相同
   P(Ink,x,y+3,x+dx,y+dy,x+w+dx+2,y+dy,x+w+dx+2,y+h+dy-2,x+w,y+h,x+w-4,y+h);
   P(X("9D8CC4"),x+4,y+2,x+dx+2,y+dy+3,x+w+dx-2,y+dy+3,x+w-1,y+2);
   for(int j=0;j<2;j++){float t=.3f+j*.32f;P(X("5A4B78"),x+10+dx*t,y+1+dy*t,x+w-6+dx*t,y+1+dy*t,x+w-6+dx*(t+.13f),y+1+dy*(t+.13f),x+10+dx*(t+.13f),y+1+dy*(t+.13f));}
   P(X("352B4C"),x+w,y+4,x+w+dx-1,y+dy+5,x+w+dx-1,y+h+dy-4,x+w,y+h-3);
   P(Tier[s],x+w+4,y+17,x+w+dx-5,y+5,x+w+dx-5,y+12,x+w+4,y+24);
   for(int j=0;j<3;j++)P(Ink,x+w+5,y+40+j*10,x+w+dx-5,y+27+j*10,x+w+dx-5,y+31+j*10,x+w+5,y+44+j*10);
   var st=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(1,h/(77f*2f));Face(0,0,w,154,s);g.Restore(st);End("REStorageUnit_"+Sizes[s]);}}
 public static void Run(string a){o=a;Array();Units();}
}
'@
[D]::Run($Out)
