param([string]$Out)
# 畫 RE 線纜圖集與選單圖示。由 draw_textures.ps1 呼叫
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Imaging;
public static class K{
 static Graphics g;static Bitmap b;
 static Color X(string h,int a=255){int v=Convert.ToInt32(h,16);return Color.FromArgb(a,v>>16&255,v>>8&255,v&255);}
 static void F(float x,float y,float w,float h,Color c){using(var q=new SolidBrush(c))g.FillRectangle(q,x,y,w,h);}
 static void P(Color c,params float[] v){var p=new PointF[v.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(v[2*i],v[2*i+1]);using(var q=new SolidBrush(c))g.FillPolygon(q,p);}
 static readonly Color Ink=X("16111E");
 const float Thin=.64f; // 線纜粗細：1 = 四分之一格
 static void Oct(float r,Color c){float k=r*.45f;P(c,-k,-r,k,-r,r,-k,r,k,k,r,-k,r,-r,k,-r,-k);}
 static void Dia(float r,Color c){P(c,0,-r,r,0,0,r,-r,0);}
 // 單邊：從中心往上畫到格外（每張 128 像素，遊戲只取中間 96 像素當一格，格線在 -48）
 static void Arm(int pass){float n=-64;g.ScaleTransform(Thin,1);
  if(pass==0){F(-12,n,24,64,Ink);F(-15,-53,30,10,Ink);}
  if(pass==1){F(-9,n,18,64,X("3D3352"));F(-9,n,4,64,X("5A4C78"));F(5,n,4,64,X("5A4C78"));F(-5,n,10,64,Ink);F(-3.2f,n,6.4f,64,X("7F57BC"));F(-1.4f,n,2.8f,64,X("B99BDD"));
   F(-12,-51,24,6,X("66587F"));F(-12,-51,5,6,X("7E6F9C"));F(7,-51,5,6,X("7E6F9C"));F(-12,-48.7f,24,1.4f,X("3A2F50"));}}
 static void Cell(float cx,float cy,int links){int n=0;for(int d=0;d<4;d++)if((links&1<<d)!=0)n++;bool straight=links==5||links==10;
  for(int pass=0;pass<2;pass++){if(pass==0&&!straight){var s=g.Save();g.TranslateTransform(cx,cy);Oct(n==1?12.5f:14.5f,Ink);g.Restore(s);}
   for(int d=0;d<4;d++)if((links&1<<d)!=0){var s=g.Save();g.TranslateTransform(cx,cy);g.RotateTransform(90*d);if(d==1||d==2){}Arm(pass);g.Restore(s);}}
  if(!straight){var s=g.Save();g.TranslateTransform(cx,cy);float r=n==1?12.5f:14.5f;Oct(r,Ink);Oct(r-2,X("66587F"));Oct(r-3.8f,X("3A304E"));Dia(r-4.6f,Ink);Dia(r-6.2f,X("7F57BC"));P(X("B99BDD"),0,-(r-6.2f),(r-6.2f)*.35f,-1,0,(r-6.2f)*.4f,-(r-6.2f)*.55f,0);g.Restore(s);}
  }
 // 整張等比例變透明（.55 = 45% 透明）
 static void Fade(Bitmap m,float k){for(int y=0;y<m.Height;y++)for(int x=0;x<m.Width;x++){var c=m.GetPixel(x,y);if(c.A>0)m.SetPixel(x,y,Color.FromArgb((int)(c.A*k),c));}}
 static void Begin(int w,int h){b=new Bitmap(w,h,PixelFormat.Format32bppArgb);g=Graphics.FromImage(b);g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;}
 public static void Run(string o){o+="/Buildings/Cable";
  Begin(512,512);for(int i=0;i<16;i++){int cx=i%4*128+64,cy=(3-i/4)*128+64;g.SetClip(new Rectangle(cx-64,cy-64,128,128));Cell(cx,cy,i);}g.Dispose();Fade(b,.55f);b.Save(o+"/RECable_Atlas.png",ImageFormat.Png);
  foreach(bool hid in new[]{false,true}){Begin(128,128);var s=g.Save();g.SetClip(new Rectangle(4,0,120,128));g.TranslateTransform(64,64);g.ScaleTransform(1.9f,1.9f);Cell(0,0,10);Cell(0,0,8|2|16);g.Restore(s);
   if(hid)for(int k=0;k<4;k++){F(10+k*30,34,18,60,X("2A221A"));F(12+k*30,36,14,56,X("8A7458"));F(12+k*30,36,14,4,X("B49A78"));}
   g.Dispose();b.Save(o+"/"+(hid?"REHiddenCable_MenuIcon":"RECable_MenuIcon")+".png",ImageFormat.Png);b.Dispose();}}
}
'@
[K]::Run($Out)
