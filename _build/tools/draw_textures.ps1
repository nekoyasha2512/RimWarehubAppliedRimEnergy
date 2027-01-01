param([string]$Out, [string]$Sheet)
# 畫出 RE 建築、裝置與晶體的貼圖。用法：draw_textures.ps1 -Out <模組>\Textures\RimWarehubAppliedRimEnergy [-Sheet 總覽.png]
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;using System.Collections.Generic;using System.Drawing;using System.Drawing.Drawing2D;using System.Drawing.Imaging;using System.IO;
public static class T{
 static Graphics g; static Bitmap b; static string root; static List<string> made=new List<string>();
 static Color C(int r,int gg,int bb,int a=255){return Color.FromArgb(a,r,gg,bb);}
 static int Cl(float v){return (int)Math.Max(0,Math.Min(255,v));}
 static Color Sh(Color c,float f){return Color.FromArgb(c.A,Cl(c.R*f),Cl(c.G*f),Cl(c.B*f));}
 // 共用色：深紫灰外殼、淡紫、綠
 static readonly Color Ink=C(24,18,30),Shell=C(52,46,66),Top=C(76,67,98),Case=C(74,60,104),Lav=C(205,176,240),LavD=C(122,90,168),Dark=C(20,16,26),Off=C(36,33,44),Green=C(150,255,170),Led=C(90,240,120),Gold=C(224,186,92);
 static void Begin(int w,int h,bool smooth=false){b=new Bitmap(w,h,PixelFormat.Format32bppArgb);g=Graphics.FromImage(b);g.SmoothingMode=smooth?SmoothingMode.AntiAlias:SmoothingMode.None;g.PixelOffsetMode=smooth?PixelOffsetMode.HighQuality:PixelOffsetMode.None;g.Clear(Color.Transparent);}
 static void End(string p){g.Dispose();p=root+"/"+p+".png";Directory.CreateDirectory(Path.GetDirectoryName(p));b.Save(p,ImageFormat.Png);b.Dispose();made.Add(p);}
 static void F(float x,float y,float w,float h,Color c){using(var br=new SolidBrush(c))g.FillRectangle(br,x,y,w,h);}
 // 方塊圓角的外殼
 static void Block(float x,float y,float w,float h,Color c,int o=3){
  F(x+4,y,w-8,h,Ink);F(x,y+4,w,h-8,Ink);F(x+2,y+2,w-4,h-4,Ink);
  F(x+4,y+o,w-8,h-2*o,c);F(x+o,y+4,w-2*o,h-8,c);
  F(x+5,y+o,w-10,2,Sh(c,1.35f));F(x+o,y+5,2,h-10,Sh(c,1.2f));F(x+5,y+h-o-2,w-10,2,Sh(c,.7f));F(x+w-o-2,y+5,2,h-10,Sh(c,.75f));}
 static void Inset(float x,float y,float w,float h,Color c){F(x-1,y-1,w+2,h+2,LavD);F(x,y,w,h,c);}
 static void Label(float x,float y,float w,float h){F(x-1,y-1,w+2,h+2,LavD);F(x,y,w,h,Lav);F(x,y,w,1,C(232,214,255));}
 static void Light(float x,float y,Color c,int s=6){F(x-1,y-1,s+2,s+2,Sh(c,.5f));F(x,y,s,s,c);F(x,y,s-2,1,Sh(c,1.25f));}
 static void Shadow(float x,float y,float w,float h){F(x,y,w,h,C(0,0,0,70));}
 static void P(Color c,params float[] v){var p=new PointF[v.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(v[2*i],v[2*i+1]);using(var br=new SolidBrush(c))g.FillPolygon(br,p);}
 static void PL(Color c,float w,bool close,params float[] v){var p=new PointF[v.Length/2];for(int i=0;i<p.Length;i++)p[i]=new PointF(v[2*i],v[2*i+1]);using(var q=new Pen(c,w)){q.LineJoin=LineJoin.Round;q.StartCap=q.EndCap=LineCap.Round;if(close)g.DrawPolygon(q,p);else g.DrawLines(q,p);}}
 static void El(float x,float y,float r,Color c){using(var br=new SolidBrush(c))g.FillEllipse(br,x-r,y-r,2*r,2*r);}
 static void Glow(float x,float y,float r,Color c){using(var path=new GraphicsPath()){path.AddEllipse(x-r,y-r,2*r,2*r);using(var br=new PathGradientBrush(path)){br.CenterColor=c;br.SurroundColors=new[]{Color.FromArgb(0,c)};g.FillPath(br,path);}}}
 // 直立的切面晶體：中心、半寬、半高、傾角
 static void Gem(float x,float y,float w,float h,float deg,Color c,float pen=2){
  var s=g.Save();g.TranslateTransform(x,y);g.RotateTransform(deg);
  P(Sh(c,.82f),-w,-h*.45f,0,-h,0,h,-w,h*.55f);P(Sh(c,.62f),w,-h*.45f,0,-h,0,h,w,h*.55f);
  P(Sh(c,1.18f),-w*.45f,-h*.3f,0,-h,w*.3f,-h*.35f,w*.2f,h*.5f,-w*.4f,h*.55f);
  P(C(255,255,255,150),-w*.3f,-h*.2f,-w*.05f,-h*.7f,-w*.02f,h*.05f);
  PL(Ink,pen,true,-w,-h*.45f,0,-h,w,-h*.45f,w,h*.55f,0,h,-w,h*.55f);g.Restore(s);}

 static void Diamond(float x,float y,float r){P(LavD,x,y-r-2,x+r+2,y,x,y+r+2,x-r-2,y);P(Lav,x,y-r,x+r,y,x,y+r,x-r,y);P(C(240,226,255),x,y-r,x+r*.45f,y,x,y+r*.4f,x-r*.45f,y);}
 static void Controller(){string p="Buildings/Controller/REController";
  Begin(128,128);Block(14,6,100,36,Top);Inset(42,14,44,14,Dark);Diamond(64,21,6);Block(14,38,100,84,Shell);
  Inset(24,48,80,32,Dark);for(int i=0;i<9;i++){int[] h={8,14,11,20,16,24,18,12,9};F(30+i*8,76-h[i],5,h[i],i%3==1?Green:Lav);}
  for(int r=0;r<2;r++){Block(22,84+r*16,84,15,Case);Label(28,89+r*16,10,5);for(int i=0;i<6;i++)F(44+i*7,88+r*16,5,7,i<4-r?Green:Off);Light(94,88+r*16,Led,5);}End(p+"_south");
  Begin(128,128);Block(14,6,100,36,Top);Inset(42,14,44,14,Dark);Diamond(64,21,6);Block(14,38,100,84,Shell);for(int r=0;r<5;r++)F(28,50+r*9,72,4,Dark);
  F(42,100,6,22,Lav);F(54,100,6,22,LavD);F(66,100,6,22,Lav);F(78,100,6,22,C(150,120,196));End(p+"_north");
  Begin(128,128);Block(22,6,84,50,Top);Inset(42,18,40,20,Dark);Diamond(62,28,8);Block(22,52,84,70,Shell);F(98,58,4,58,Lav);for(int r=0;r<4;r++)F(32,66+r*12,56,4,Dark);End(p+"_east");}
 // 牆掛面板：south＝掛在北牆（面板在上緣）、north＝掛在南牆、east＝掛在西牆（左緣）
 static void Panel(string p,Color accent,Action screen){
  Begin(128,128);Shadow(24,43,80,5);Block(20,0,88,44,Shell);Inset(28,7,72,29,Dark);screen();F(28,37,72,2,accent);End(p+"_south");
  Begin(128,128);Block(20,108,88,20,Shell);F(40,113,48,4,Dark);F(28,109,72,2,accent);End(p+"_north");
  Begin(128,128);Shadow(4,101,18,5);Block(0,22,22,80,Shell);F(18,30,4,64,accent);F(5,36,8,8,Dark);F(5,50,8,34,Dark);End(p+"_east");}
 static void Arrow(float x,float y,int dir,Color c){ // dir 1 = 向上（進網路）、-1 = 向下
  F(x-3,y-(dir>0?2:9),6,11,c);if(dir>0)P(c,x-9,y-1,x,y-11,x+9,y-1);else P(c,x-9,y+1,x,y+11,x+9,y+1);}
 static void Panels(){
  Panel("Buildings/Terminal/RETerminal",Lav,()=>{F(34,12,36,3,Lav);F(34,18,54,3,Green);F(34,24,44,3,Lav);F(34,30,24,3,Green);Diamond(90,14,4);});
  Panel("Buildings/InputBus/REInputBus",C(110,225,130),()=>{for(int i=0;i<3;i++)Arrow(44+i*20,22,1,C(110,225,130));});
  Panel("Buildings/OutputBus/REOutputBus",C(245,170,80),()=>{for(int i=0;i<3;i++)Arrow(44+i*20,21,-1,C(245,170,80));});
  Panel("Buildings/StorageBus/REStorageBus",C(110,170,245),()=>{Color c=C(110,170,245);for(int i=0;i<2;i++)for(int j=0;j<3;j++){F(38+j*18,10+i*13,16,11,c);F(40+j*18,12+i*13,12,7,Sh(c,.45f));F(44+j*18,14+i*13,4,2,c);}});}
 static readonly string[] Sizes={"8x","16x","32x","64x","128x","256x"};
 static Color X(string h){return Color.FromArgb(unchecked((int)Convert.ToUInt32(h.Length==6?"FF"+h:h,16)));}
 // 驅動陣列與儲存單元：照舊專案定案的預覽圖（AR4b_textures_v2 上半部、AR4b_units_v13）逐像素還原
 static void Array(){string p="Buildings/DriveArray/";
  string[] n={"Green","Yellow","Red"},c={"5AF078","FAD246","F54646"},d={"2D783C","7D6923","7A2323"};for(int i=0;i<3;i++){Begin(8,8);F(0,0,8,8,X(d[i]));F(1,1,6,6,X(c[i]));End(p+"Slot/REDriveArray_LED_"+n[i]);}
}
 static void Hub(){string p="Buildings/SupplyHub/RESupplyHub";
  Action top=()=>{Block(12,6,104,58,Top);Inset(26,16,76,38,Dark);F(36,38,56,5,Gold);F(40,43,5,9,Gold);F(83,43,5,9,Gold);P(Lav,64,19,74,28,67,28,67,36,61,36,61,28,54,28);};
  Begin(128,128);top();Block(12,60,104,62,Shell);for(int i=0;i<4;i++){Block(20+i*22,70,22,30,Case);F(26+i*22,76,10,8,i%2==0?Lav:Gold);F(26+i*22,88,10,4,Green);}F(24,106,80,4,Dark);Light(100,105,Led,6);End(p+"_south");
  Begin(128,128);top();Block(12,60,104,62,Shell);for(int r=0;r<4;r++)F(26,72+r*9,76,4,Dark);F(46,108,6,14,Lav);F(60,108,6,14,Gold);F(74,108,6,14,Lav);End(p+"_north");
  Begin(128,128);Block(18,6,92,66,Top);Inset(32,18,64,42,Dark);F(40,44,48,5,Gold);F(44,49,5,8,Gold);F(79,49,5,8,Gold);P(Lav,64,22,74,31,67,31,67,41,61,41,61,31,54,31);Block(18,68,92,54,Shell);F(102,74,4,42,Gold);for(int r=0;r<3;r++)F(30,80+r*11,60,4,Dark);End(p+"_east");}
 static void Bridge(){Begin(256,256,true);
  P(Ink,60,8,196,8,248,60,248,196,196,248,60,248,8,196,8,60);P(Shell,62,13,194,13,243,62,243,194,194,243,62,243,13,194,13,62);P(Top,66,20,190,20,236,66,220,72,186,38,70,38,36,72,20,66);
  El(128,128,92,Ink);El(128,128,88,Case);El(128,128,76,Ink);El(128,128,72,Dark);Glow(128,128,72,C(190,130,255,230));Glow(128,128,40,C(255,240,255,250));
  for(int k=0;k<3;k++){var s=g.Save();g.TranslateTransform(128,128);g.RotateTransform(k*60+15);using(var q=new Pen(C(214,186,255,190),4))g.DrawArc(q,-54,-22,108,44,0,300);g.Restore(s);}
  for(int k=0;k<4;k++){var s=g.Save();g.TranslateTransform(128,128);g.RotateTransform(45+90*k);P(Ink,-17,-124,17,-124,20,-76,-20,-76);P(Top,-13,-120,13,-120,16,-80,-16,-80);Gem(0,-98,7,15,0,Lav,2);g.Restore(s);}
  for(int k=0;k<12;k++){double a=Math.PI*k/6+.13;El(128+(float)Math.Cos(a)*82,128+(float)Math.Sin(a)*82,3.2f,k%3==0?Green:Lav);}
  P(Ink,104,222,152,222,152,240,104,240);P(Dark,107,225,149,225,149,237,107,237);F(112,229,32,4,Lav);End("Buildings/QuantumBridge/REQuantumBridge");}
 static void Transmitter(){Begin(128,128,true);var no=g.SmoothingMode;g.SmoothingMode=SmoothingMode.None;Block(18,70,92,52,Shell);Block(30,60,68,18,Top);Inset(28,90,42,20,Dark);
  for(int i=0;i<6;i++){int[] h={4,9,14,9,12,5};F(32+i*6,100-h[i]/2f,4,h[i],Green);}for(int i=0;i<3;i++)Light(80+i*9,96,i==2?C(255,206,66):Led,5);g.SmoothingMode=no;
  PL(Ink,9,false,64,64,64,36);PL(Lav,4,false,64,64,64,36);PL(Ink,5,false,46,64,64,42,82,64);PL(LavD,2,false,46,64,64,42,82,64);
  foreach(int r in new[]{18,29,40}){using(var q=new Pen(C(24,18,30,170),6))for(int s=0;s<2;s++)g.DrawArc(q,64-r,26-r,2*r,2*r,s==0?-32:148,64);using(var q=new Pen(C(170,255,190,r==18?255:r==29?215:160),3))for(int s=0;s<2;s++)g.DrawArc(q,64-r,26-r,2*r,2*r,s==0?-32:148,64);}
  El(64,26,10,Ink);El(64,26,7,Lav);El(62,24,3,Color.White);End("Buildings/Transmitter/RETransmitter");}
 static void Incubator(){Begin(128,128,true);g.SmoothingMode=SmoothingMode.None;Block(12,78,104,44,Shell);Block(22,4,84,18,Top);F(30,16,4,68,Ink);F(94,16,4,68,Ink);
  Block(18,72,92,16,Case);g.SmoothingMode=SmoothingMode.AntiAlias;F(34,20,60,54,C(120,170,220,95));Glow(64,60,36,C(200,170,255,200));
  Gem(50,56,8,20,-10,C(196,170,240));Gem(79,58,7,17,12,C(186,160,232));Gem(64,49,10,26,2,C(222,200,255));
  P(C(255,255,255,70),38,22,46,22,42,72,36,72);PL(Ink,3,true,34,20,94,20,94,74,34,74);
  g.SmoothingMode=SmoothingMode.None;F(26,8,76,3,Lav);F(26,96,76,20,Dark);Light(20,80,Led,5);Light(103,80,C(120,200,255),5);End("Buildings/CrystalIncubator/RECrystalIncubator");}
 static void Bench(){string p="Buildings/ComponentBench/REComponentBench";
  Action<int> tools=(oy)=>{ // 桌面上的工具：螢幕、切割臂、零件盤
   Inset(28,oy+14,70,40,Dark);F(36,oy+22,30,3,Lav);F(36,oy+30,50,3,Green);F(36,oy+38,40,3,Lav);Diamond(88,oy+24,4);
   Inset(130,oy+10,124,54,C(38,33,50));for(int i=1;i<8;i++)F(130+i*15.5f,oy+10,1,54,C(58,50,78));for(int i=1;i<4;i++)F(130,oy+10+i*13.5f,124,1,C(58,50,78));
   F(182,oy+2,20,22,Ink);F(185,oy+4,14,18,LavD);F(189,oy+22,6,12,Lav);g.SmoothingMode=SmoothingMode.AntiAlias;Glow(192,oy+44,18,C(200,170,255,220));Gem(192,oy+46,7,14,8,C(222,200,255));Gem(152,oy+42,5,11,-20,C(196,170,240));g.SmoothingMode=SmoothingMode.None;
   F(222,oy+34,18,22,Case);Label(225,oy+37,12,7);F(225,oy+48,12,3,Green);
   for(int i=0;i<3;i++)for(int j=0;j<2;j++){Inset(282+i*26,oy+14+j*24,20,17,Dark);F(286+i*26,oy+19+j*24,12,7,i==0?Gold:i==1?Lav:C(150,156,168));}};
  Begin(384,128);Block(4,14,376,82,Top);tools(20);Block(4,92,376,32,Shell);for(int i=0;i<4;i++){Block(16+i*92,97,76,22,Case);F(44+i*92,106,20,4,Lav);}End(p+"_south");
  Begin(384,128);Block(4,32,376,92,Top);tools(44);Block(4,6,376,30,Shell);for(int i=0;i<9;i++)F(24+i*38,16,26,5,Dark);End(p+"_north");
  Begin(128,384);Block(10,4,108,344,Top);Block(10,342,108,38,Shell);F(24,356,80,5,Dark);F(24,366,80,5,Dark);
   Inset(26,20,60,78,Dark);F(34,30,3,50,Lav);F(46,30,3,36,Green);F(58,30,3,56,Lav);Diamond(76,38,4);
   Inset(20,122,84,124,C(38,33,50));for(int i=1;i<8;i++)F(20,122+i*15.5f,84,1,C(58,50,78));for(int i=1;i<5;i++)F(20+i*17,122,1,124,C(58,50,78));F(86,172,28,22,Ink);F(88,175,22,16,LavD);F(74,180,14,6,Lav);
   g.SmoothingMode=SmoothingMode.AntiAlias;Glow(58,184,20,C(200,170,255,220));Gem(58,184,7,14,8,C(222,200,255));Gem(48,146,5,11,-20,C(196,170,240));g.SmoothingMode=SmoothingMode.None;F(40,212,24,20,Case);Label(43,215,10,8);
   for(int i=0;i<3;i++)for(int j=0;j<2;j++){Inset(32+j*32,264+i*25,22,18,Dark);F(37+j*32,269+i*25,12,7,i==0?Gold:i==1?Lav:C(150,156,168));}End(p+"_east");}
 static void Items(){
  Begin(64,64,true);P(C(0,0,0,70),12,48,52,56,56,52,16,44);var st=g.Save();g.TranslateTransform(32,31);g.RotateTransform(-14);g.SmoothingMode=SmoothingMode.AntiAlias;F(-22,-15,44,30,Ink);F(-20,-13,40,26,Case);F(-20,-13,40,2,C(122,104,160));F(-20,6,40,4,Lav);F(-15,-8,13,10,Gold);F(-15,-4,13,1,Sh(Gold,.6f));F(-9,-8,1,10,Sh(Gold,.6f));F(4,-7,11,3,Green);F(4,-2,8,3,Lav);g.Restore(st);End("Things/SyncCard/RESyncCard");
  Begin(128,128,true);El(64,112,34,C(0,0,0,50));g.SmoothingMode=SmoothingMode.None;F(84,8,9,34,Ink);F(87,10,3,32,Lav);F(82,4,13,9,Ink);F(85,6,7,5,Green);Block(30,30,68,86,Shell);Inset(39,40,50,34,Dark);F(44,46,26,3,Lav);F(44,53,38,3,Green);F(44,60,30,3,Lav);F(44,67,16,3,Green);for(int i=0;i<3;i++)for(int j=0;j<2;j++){F(40+i*17,82+j*13,14,10,Ink);F(41+i*17,83+j*13,12,8,i==1&&j==0?Lav:Case);}F(24,52,8,34,Ink);F(26,54,5,30,Top);End("Things/WirelessTerminal/REWirelessTerminal");
  string r="Things/Rymtus/";
  Color fl=C(218,190,255),fw=C(146,134,152),core=C(176,96,255);
  float[][][] piles={new[]{new[]{62f,70,15,36,-6}},new[]{new[]{44f,72,13,31,-16},new[]{80f,74,13,30,14},new[]{62f,66,14,37,0}},new[]{new[]{34f,74,12,27,-24},new[]{94f,74,12,27,22},new[]{48f,64,13,34,-9},new[]{79f,62,13,34,8},new[]{64f,80,14,30,2}}};
  string[] ab={"a","b","c"};
  for(int i=0;i<3;i++){
   Begin(128,128,true);using(var br=new SolidBrush(C(0,0,0,55)))g.FillEllipse(br,64-22-i*13,92,44+i*26,20);Glow(64,68,40+i*8,C(200,160,255,70));foreach(var q in piles[i])Gem(q[0],q[1],q[2],q[3],q[4],fl,2.5f);End(r+"RymtusFlawless/RymtusFlawless_"+ab[i]);
   Begin(128,128,true);using(var br=new SolidBrush(C(0,0,0,55)))g.FillEllipse(br,64-22-i*13,92,44+i*26,20);foreach(var q in piles[i]){Gem(q[0],q[1]+4,q[2]*1.05f,q[3]*.82f,q[4]*1.3f,fw,2.5f);var s=g.Save();g.TranslateTransform(q[0],q[1]+4);g.RotateTransform(q[4]*1.3f);PL(C(52,44,58),1.8f,false,-8,-9,-2,-3,-6,5,2,13);PL(C(52,44,58),1.6f,false,7,-12,3,-5,8,2);P(C(170,120,210),-1,12,5,8,6,17);g.Restore(s);}End(r+"RymtusFlawed/RymtusFlawed_"+ab[i]);
   float[][] seeds=i==0?new[]{new[]{64f,72,15}}:i==1?new[]{new[]{46f,70,13},new[]{80f,68,13},new[]{63f,86,14}}:new[]{new[]{38f,66,12},new[]{64f,58,13},new[]{90f,66,12},new[]{49f,84,13},new[]{78f,86,14}};
   Begin(128,128,true);using(var br=new SolidBrush(C(0,0,0,55)))g.FillEllipse(br,64-22-i*13,88,44+i*26,20);foreach(var q in seeds){El(q[0],q[1],q[2]+2,Ink);El(q[0],q[1],q[2],C(214,204,190));El(q[0]-1,q[1]-2,q[2]*.8f,C(236,229,218));Glow(q[0],q[1],q[2]*.85f,C(180,130,240,210));Gem(q[0],q[1],q[2]*.25f,q[2]*.55f,12,fl,1);El(q[0]-q[2]*.4f,q[1]-q[2]*.5f,q[2]*.16f,C(255,255,255,220));}End(r+"RymtusEmbryo/RymtusEmbryo_"+ab[i]);
   float[][] cs=i==0?new[]{new[]{64f,66,27}}:i==1?new[]{new[]{42f,62,20},new[]{84f,72,20}}:new[]{new[]{40f,54,18},new[]{86f,54,18},new[]{63f,84,19}};
   Begin(128,128,true);foreach(var q in cs){float R=q[2];Glow(q[0],q[1],R*1.75f,C(190,110,255,150));using(var br=new SolidBrush(C(0,0,0,55)))g.FillEllipse(br,q[0]-R*.8f,q[1]+R*.75f,R*1.6f,R*.5f);
    var h=new float[12];for(int k=0;k<6;k++){h[2*k]=q[0]+(float)Math.Sin(Math.PI*k/3)*R;h[2*k+1]=q[1]-(float)Math.Cos(Math.PI*k/3)*R;}
    float[] f={1.25f,.95f,.6f,.5f,.7f,1.05f};for(int k=0;k<6;k++){int m=(k+1)%6;P(Sh(core,f[k]),q[0],q[1],h[2*k],h[2*k+1],h[2*m],h[2*m+1]);}
    PL(Ink,2.5f,true,h);var hi=new float[12];for(int k=0;k<12;k++)hi[k]=(k%2==0?q[0]:q[1])+(h[k]-(k%2==0?q[0]:q[1]))*.52f;P(C(214,166,255),hi);PL(C(246,226,255),1.5f,true,hi);Glow(q[0],q[1],R*.5f,C(255,255,255,255));}End(r+"RymtusCore/RymtusCore_"+ab[i]);}}
 static Image Load(string p){return Image.FromFile(root+"/"+p+".png");}
 static void About(string dir){
  Begin(640,360,true);using(var br=new LinearGradientBrush(new Rectangle(0,0,640,360),C(40,33,54),C(20,16,28),90f))g.FillRectangle(br,0,0,640,360);
  g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;
  F(0,262,640,24,Ink);F(0,265,640,18,X("3D3352"));F(0,265,640,4,X("5A4C78"));F(0,279,640,4,X("5A4C78"));F(0,269,640,10,Ink);F(0,271,640,6,X("7F57BC"));F(0,273,640,2,X("B99BDD"));for(int i=0;i<7;i++){F(30+i*96,259,12,30,Ink);F(32+i*96,261,8,26,X("66587F"));}
  using(var im=Load("Buildings/DriveArray/REDriveArray_south"))g.DrawImage(im,192,120,256,128);
  for(int i=0;i<6;i++)using(var im=Load("Buildings/DriveArray/Slot/REDriveArray_Slot_"+Sizes[i]))g.DrawImage(im,192+23+30*i-13,120+20,26,77);
  for(int i=0;i<6;i++)using(var im=Load("Buildings/DriveArray/Slot/REDriveArray_LED_"+(i==4?"Yellow":i==5?"Red":"Green")))g.DrawImage(im,192+23+30*i-4,120+100,8,8);
  using(var im=Load("Buildings/Controller/REController_south"))g.DrawImage(im,40,128,128,128);using(var im=Load("Buildings/CrystalIncubator/RECrystalIncubator"))g.DrawImage(im,474,128,128,128);
  g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;var fmt=new StringFormat{Alignment=StringAlignment.Center};
  using(var f=new Font("Segoe UI Semibold",34,GraphicsUnit.Pixel))using(var br=new SolidBrush(C(240,228,255)))g.DrawString("RimWarehub: Applied RimEnergy",f,br,new RectangleF(0,22,640,50),fmt);
  using(var f=new Font("Microsoft JhengHei UI",24,GraphicsUnit.Pixel))using(var br=new SolidBrush(Lav))g.DrawString("邊緣倉儲：應用能源",f,br,new RectangleF(0,70,640,40),fmt);
  using(var f=new Font("Segoe UI",18,GraphicsUnit.Pixel))using(var br=new SolidBrush(C(196,184,214)))g.DrawString("Digital storage networks powered by Rymtus crystals",f,br,new RectangleF(0,306,640,40),fmt);
  g.Dispose();b.Save(dir+"/Preview.png",ImageFormat.Png);b.Dispose();
  Begin(64,64,true);g.SmoothingMode=SmoothingMode.None;Block(2,2,60,60,Shell);g.SmoothingMode=SmoothingMode.AntiAlias;Glow(32,32,28,C(200,160,255,190));Gem(32,32,13,25,0,C(218,190,255),2.5f);g.Dispose();b.Save(dir+"/ModIcon.png",ImageFormat.Png);b.Dispose();}
 public static void Run(string o,string about,string sheet){root=o;Controller();Panels();Array();Hub();Bridge();Transmitter();Incubator();Bench();Items();if(about!="")About(about);
  if(sheet=="")return;var bmp=new Bitmap(1500,1240);using(var q=Graphics.FromImage(bmp)){q.Clear(C(92,82,70));int x=8,y=8,row=0;foreach(var p in made)using(var im=Image.FromFile(p)){if(x+im.Width>1490){x=8;y+=row+8;row=0;}q.DrawImage(im,x,y,im.Width,im.Height);x+=im.Width+8;row=Math.Max(row,im.Height);}}bmp.Save(sheet,ImageFormat.Png);}
}
'@
$about = Join-Path $PSScriptRoot '..\..\About'
& (Join-Path $PSScriptRoot 'draw_drives.ps1') -Out $Out
& (Join-Path $PSScriptRoot 'draw_cables.ps1') -Out $Out
[T]::Run($Out, (Resolve-Path $about).Path, "$Sheet")
