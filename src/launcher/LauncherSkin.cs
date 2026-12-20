using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BallanceHD
{
    // Geometry and hit testing use the same 1060 x 660 coordinate space.
    sealed partial class LauncherForm
    {
        Bitmap backdrop;
        bool keyboardFocus;
        RectangleF hovered;
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

        float Fit(float dpi)
        {
            var a = Screen.FromControl(this).WorkingArea;
            return Math.Min(dpi, Math.Min((a.Width - 12f)/W, (a.Height - 12f)/H));
        }

        static Color Ink(int rgb) { return BladeCanvas.Rgb(rgb); }
        static RectangleF R(float x,float y,float w,float h) { return new RectangleF(x,y,w,h); }

        static void Line(Graphics g, int color, float x, float y, float x2, float y2, float w = 1)
        {
            using (var p = new Pen(Ink(color),w)) g.DrawLine(p,x,y,x2,y2);
        }

        static void PaintBox(Graphics g, RectangleF r, float rad, int a, int b, int edge, bool glossy = false)
        {
            using (var brush = new LinearGradientBrush(r, Ink(a), Ink(b), 90f))
            {
                if (glossy) brush.InterpolationColors = new ColorBlend {
                    Positions = new[] {0f,.47f,.51f,1f},
                    Colors = new[] {Ink(a), Ink(b), ControlPaint.Dark(Ink(b),.34f), Ink(b)}
                };
                if (rad == 0) g.FillRectangle(brush,r);
                else BladeCanvas.FillRound(g,brush,r,rad);
            }
            if (edge < 0) return;
            using (var p = new Pen(Ink(edge))) BladeCanvas.DrawRound(g,p,r,rad);
        }

        static void Caption(Graphics g, string text, RectangleF rect, float size, int color = 0xfff6df,
                            string family = "Trebuchet MS", bool bold = false, StringAlignment align = StringAlignment.Center)
        {
            using (var f = new Font(family, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(Ink(color)))
            using (var shadow = new SolidBrush(Color.FromArgb(140,12,7,18)))
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap)) {
                fmt.Alignment = align;
                fmt.LineAlignment = StringAlignment.Center;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                rect.Offset(0,2);
                g.DrawString(text,f,shadow,rect,fmt);
                rect.Offset(0,-2);
                g.DrawString(text,f,b,rect,fmt);
            }
        }

        static void Ball(Graphics g,float x,float y,float d,bool gold = false)
        {
            var r = R(x-d/2,y-d/2,d,d);
            using (var path = new GraphicsPath()) {
                path.AddEllipse(r);
                using (var b = new PathGradientBrush(path)) {
                    b.CenterPoint = new PointF(x-d*.16f,y-d*.26f);
                    b.InterpolationColors = new ColorBlend {
                        Positions = new[] {0f,.16f,.45f,.85f,1f},
                        Colors = new[] { Ink(gold ? 0xf6b458 : 0xbfbabd), Ink(gold ? 0x5d2917 : 0x33303c),
                            Ink(gold ? 0xc36a31 : 0x999495), Ink(gold ? 0xffd789 : 0xf3eeea), Color.White }
                    };
                    g.FillPath(b,path);
                }
                g.DrawPath(Pens.Black,path);
            }
        }

        static void TabIcon(Graphics g,int id,float x,float y,int color)
        {
            var state = g.Save();
            g.TranslateTransform(x-14,y-14);
            using (var p = new Pen(Ink(color),1.6f)) {
                p.LineJoin = LineJoin.Round;
                switch(id) {
                    case 1:
                        g.DrawRectangle(p,2,4,24,16);
                        g.DrawLine(p,9,25,19,25); g.DrawLine(p,14,20,14,25);
                        g.DrawLines(p,new[]{new Point(5,16),new Point(10,11),new Point(14,15),new Point(19,9),new Point(23,14)});
                        g.DrawLine(p,7,8,8,8); break;
                    case 2:
                        g.DrawPolygon(p,new[]{new Point(6,7),new Point(22,7),new Point(25,11),new Point(27,22),new Point(24,23),
                            new Point(18,18),new Point(10,18),new Point(4,23),new Point(1,22),new Point(3,11)});
                        g.DrawLine(p,6,13,12,13);g.DrawLine(p,9,10,9,16);g.DrawEllipse(p,18,14,1,1);
                        g.DrawEllipse(p,21,11,1,1);g.DrawLine(p,14,7,14,4);g.DrawLine(p,14,4,18,4);break;
                    case 3:
                        foreach (var pt in new[]{new Point(14,6),new Point(14,22),new Point(6,14),new Point(22,14)})
                            g.DrawEllipse(p,pt.X-4,pt.Y-4,8,8);
                        break;
                    case 4:
                        g.DrawLine(p,4,26,4,3);g.DrawBezier(p,4,3,13,-1,16,10,25,4);
                        g.DrawLine(p,25,4,25,17);g.DrawBezier(p,25,17,14,22,12,12,4,16);
                        g.DrawLine(p,1,26,9,26);break;
                    case 5:
                        for (int j=0;j<3;j++) {
                            int pos = j==0 ? 9 : j==1 ? 20 : 12;
                            g.DrawLine(p,3,6+8*j,25,6+8*j); g.DrawLine(p,pos,3+8*j,pos,9+8*j);
                        }
                        break;
                }
            }
            g.Restore(state);
        }

        void ClearBackdrop()
        {
            if (backdrop != null) backdrop.Dispose();
            backdrop = null;
        }

        // Use the same gameplay screenshot as the README. Crop away the HUD.
        void Background(Graphics g)
        {
            int w = (int)Math.Round(W*renderScale), h = (int)Math.Round(H*renderScale);
            if (backdrop == null || backdrop.Width != w || backdrop.Height != h) {
                ClearBackdrop();
                backdrop = new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                backdrop.SetResolution(96,96);
                using (var bg = Graphics.FromImage(backdrop)) {
                    bg.ScaleTransform(renderScale,renderScale);
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    bg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    bg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    bg.Clear(Ink(0x302b39));
                    PaintBox(bg,R(1,1,W-2,H-2),19,0xe4ddca,0x897c78,0xffefd0);
                    using (var clip = BladeCanvas.Round(R(5,5,1050,650),15)) bg.SetClip(clip);
                    var saved = bg.Save();
                    var left = R(5,41,502,614);
                    bg.SetClip(left,CombineMode.Intersect);
                    using (var stream = typeof(LauncherForm).Assembly.GetManifestResourceStream("level.png"))
                    using (var scene = Image.FromStream(stream))
                        bg.DrawImage(scene,R(-399,-12,1320,742.5f));
                    using (var tint = new LinearGradientBrush(left,Color.Black,Color.Black,90f)) {
                        tint.InterpolationColors = new ColorBlend {
                            Positions = new[]{0f,.14f,.38f,.71f,.91f,1f},
                            Colors = new[]{Ink(0x454059),Color.FromArgb(208,102,90,116),Color.FromArgb(0,227,144,99),
                                Color.FromArgb(0,248,172,111),Color.FromArgb(201,120,73,71),Ink(0x39263a)}
                        };
                        bg.FillRectangle(tint,left);
                    }
                    bg.Restore(saved);
                    var panel=R(507,41,548,614);
                    using (var b=new LinearGradientBrush(panel,Color.Black,Color.Black,67f)) {
                        b.InterpolationColors = new ColorBlend {Positions=new[]{0f,.56f,1f},
                            Colors=new[]{Ink(0x2a293c),Ink(0x4a393a),Ink(0x252231)}};
                        bg.FillRectangle(b,panel);
                    }
                    Line(bg,0x181724,509,41,509,655,3); Line(bg,0xa69382,507,41,507,655);
                    PaintBox(bg,R(5,5,1050,36),0,0x423e4d,0x2b2a37,-1,true);
                    Line(bg,0x887f86,5,41,1055,41);
                    Ball(bg,29,23,17);
                    Caption(bg,"H D   L A U N C H E R",R(43,5,153,36),12,0xede8e1,"Verdana",true);
                    Line(bg,0x756f75,204,23,898,23);
                    Caption(bg,"v"+Version.Text,R(900,5,68,36),13,0xcac5d6,"Verdana");
                    Caption(bg,"Ballance",R(6,49,500,104),85,0xfff8e2,"Century Gothic");
                    Caption(bg,"H D   E D I T I O N",R(5,149,502,29),16,0xfff5dc,"Century Gothic");
                    Line(bg,0xd3c2b9,100,164,168,164);Line(bg,0xd3c2b9,344,164,412,164);
                    Line(bg,0x705457,510,569,1054,569);
                }
            }
            var st = g.Save();
            g.ResetTransform();
            g.DrawImage(backdrop, new Rectangle(0,0,w,h), 0,0,w,h, GraphicsUnit.Pixel);
            g.Restore(st);
        }

        void ActionArea(Graphics g,RectangleF r,Action click,string hint=null)
        {
            hits.Add(new Hit{ R=r,OnClick=click,Tip=hint });
            if (hovered==r)
                using (var b = new SolidBrush(Color.FromArgb(26,255,225,171)))
                    BladeCanvas.FillRound(g,b,r,Math.Min(16,r.Height/2));
        }

        void DrawPlay(Graphics g)
        {
            var r=R(88,538,343,70);
            PaintBox(g,r,35,0xf5ab68,0xa54b26,0xffdfae,true);
            using (var rail=new GraphicsPath()) {
                rail.AddArc(73,530,86,86,270,-180);
                rail.AddLine(116,616,382,616);rail.AddLine(382,616,374,607);
                rail.AddArc(82,539,68,68,90,180);
                rail.AddLine(116,539,131,539);rail.AddLine(131,539,137,530);rail.CloseFigure();
                using (var br=new LinearGradientBrush(rail.GetBounds(),Ink(0xffdf95),Ink(0x985732),90f)) {
                    br.SetSigmaBellShape(.5f);
                    g.FillPath(br,rail);
                }
                using (var p=new Pen(Ink(0x462117),1.6f))g.DrawPath(p,rail);
                Line(g,0xffde9d,116,614,378,614);
            }
            Ball(g,121,573,52,true);
            Caption(g,T.German?"S P I E L E N":"P L A Y",R(142,538,272,70),23,0xfff6d8,"Verdana",true);
            ActionArea(g,r,PlayNow,"Ctrl + Enter");
        }

        void ResetPage()
        {
            var s=settings;
            var defaults=new HdSettings();
            var pad=new PadConfig();
            switch (cur) {
                case 0:
                    s.Mode=defaults.Mode; s.Widescreen=defaults.Widescreen;
                    s.Pad=defaults.Pad; s.Prompts=defaults.Prompts;
                    s.GameLanguage=T.WindowsGerman?0:1; s.SkipIntro=defaults.SkipIntro;
                    break;
                case 1:
                    s.Display=defaults.Display; s.Mode=defaults.Mode; s.Width=s.Height=0;
                    s.Msaa=defaults.Msaa; s.Fps=defaults.Fps; s.Widescreen=defaults.Widescreen;break;
                case 2:
                    s.Pad=defaults.Pad; s.Prompts=defaults.Prompts; s.Deadzone=defaults.Deadzone;
                    padCfg.AnalogRoll=pad.AnalogRoll; padCfg.FreeCamera=pad.FreeCamera;
                    padCfg.InvertY=pad.InvertY; padCfg.CameraSpeed=pad.CameraSpeed;break;
                case 3:
                    foreach (var a in PadConfig.Actions) padCfg.Map[a.Key]=a.Default;
                    break;
                case 4:
                    s.GameLanguage=T.WindowsGerman?0:1; s.SkipIntro=defaults.SkipIntro;
                    s.ShowFps=defaults.ShowFps; s.UiLanguage=defaults.UiLanguage; break;
                case 5:
                    s.Sounds=defaults.Sounds; sounds.Enabled=s.Sounds; s.UpdateCheck=defaults.UpdateCheck;break;
            }
            ShowStatus(T.Get("reset_done"));
        }


        void DrawSetting(Graphics g, Page page, int i, RectangleF r)
        {
            var row=page.Rows[i];
            string value=row.Value();
            bool selected=(keyboardFocus && i==focus) || hovered==r;
            bool toggle=row.Kind==RowKind.Toggle;
            float mid=r.Top+r.Height/2;
            if(selected) {
                using(var brush=new SolidBrush(Color.FromArgb(44,255,190,103)))
                    BladeCanvas.FillRound(g,brush,r,10);
            }
            if(i+1<page.Rows.Count)Line(g,0x645458,r.X,r.Bottom,r.Right,r.Bottom);
            bool nativeOnly=cur==1 && row.Label==T.Get("gfx_res") && settings.Mode=="borderless";
            float height = Math.Min(34,r.Height-5);
            var pill=R(r.Right-252,mid-height/2,252,height);
            int color=selected?0xffce81:0xfff6e5;
            Caption(g,row.Label,R(r.X,r.Y,toggle?340:235,r.Height),r.Height<43?15:16.5f,color,"Trebuchet MS",false,StringAlignment.Near);
            if(toggle) {
                bool on=row.IsOn();
                Caption(g,value,R(r.Right-148,r.Top,64,r.Height),15,0xffe6c6,"Trebuchet MS",false,StringAlignment.Far);
                PaintBox(g,R(r.Right-72,mid-15,70,30),15,on?0x93491f:0x15141c,on?0xf9a555:0x534d5b,0xaba2a4);
                Ball(g,r.Right-(on?18:56),mid,23);
            } else if(row.Kind==RowKind.Info) {
                Caption(g,value,pill,14,0xd1c4bf);
            } else {
                bool arrows=row.Change!=null && !nativeOnly;
                PaintBox(g,pill,17,0x151320,0x332d38,selected?0xe5a863:0x736570);
                if(arrows) {
                    using(var brush=new SolidBrush(Ink(0xf4b969)))
                        foreach(int side in new[]{-1,1}) {
                            float x=side<0?pill.Left+12:pill.Right-12;
                            g.FillPolygon(brush,new[]{new PointF(x,mid),new PointF(x-side*10,mid-7),new PointF(x-side*10,mid+7)});
                        }
                }
                Caption(g,value,RectangleF.Inflate(pill,arrows?-26:-5,0),15,nativeOnly?0xddd2c4:0xffefd7);
            }
            if(nativeOnly) {
                hits.Add(new Hit{R=r,Hand=false,Tip=T.German?"Randloses Vollbild verwendet die Monitorauflösung.":"Borderless mode uses the desktop resolution."});
            } else AddRowHits(page,i,r,pill);
        }

        void About()
        {
            MessageBox.Show(this,T.Get("i_patch")+"\n"+T.Get("i_thirdparty")+"\n\n"+T.Get("credits")+
                "\n\n"+T.Get("st_folder")+" "+gameDir, T.Get("about"),MessageBoxButtons.OK,MessageBoxIcon.Information);
        }

        void Render(Graphics g)
        {
            hits.Clear();
            Background(g);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
            for(int j=0;j<2;j++) {
                var rect=R(980+j*32,12,25,22);
                PaintBox(g,rect,11,0x7d7480,0x443f4d,0xb7aca3,true);
                Caption(g,j==0?"?":"×",rect,17);
                ActionArea(g,rect,j==0?(Action)About:CloseWithSound,T.Get(j==0?"about":"btn_close"));
            }
            ActionArea(g,R(57,62,400,123),()=>SelectPage(0),T.Get("nav_start")+" · Home");
            DrawPlay(g);
            for(int j=1;j<=5;j++) {
                int id=j;
                var r=R(530+(j-1)*101,65,97,72);
                bool on=j==cur;
                PaintBox(g,r,11,on?0xd6945b:0x4c4957,on?0x914421:0x302c39,on?0xffbe71:0x59535d,true);
                int ink=on?0xffedc2:0xe9e4ea;
                TabIcon(g,j,r.X+49,r.Y+23,ink);
                Caption(g,pages[j].Title,R(r.X,r.Y+40,97,25),14,ink);
                ActionArea(g,r,()=>SelectPage(id));
            }
            var p=pages[cur];
            string heading=cur==3?(T.German?"Tastenbelegung":"Button layout"):p.Title;
            float cy=cur==3?163:181;
            float gap=cur==3?116:cur==2?93:70;
            foreach(int side in new[]{-1,1}) {
                float x=781+side*gap;
                Line(g,0x1c1620,x,cy+2,781+side*238,cy+2,2);
                Line(g,0xd2bda5,x,cy,781+side*238,cy);
                Ball(g,x,cy,9,true);
            }
            Caption(g,heading,R(531,cy-21,500,42),cur==3?23:26,0xfff4db,"Century Gothic");
            float rowH=cur==3?34:cur==5?48:Math.Min(62,335/p.Rows.Count);
            float top=cur==3?185:210;
            for (int i=0;i<p.Rows.Count;i++)
                DrawSetting(g,p,i,R(539,top+i*rowH,483,rowH));

            if(cur==5) {
                if(labsLogo!=null)g.DrawImage(labsLogo,R(543,463,41,41));
                Caption(g,"BockwurstWilly Labs",R(590,460,180,25),15);
                Caption(g,"bockwurstwilly.github.io",R(590,482,180,22),13,0xecc991);
                ActionArea(g,R(540,460,237,46),()=>Updater.OpenPage("https://bockwurstwilly.github.io/"));
                Caption(g,T.Get("st_found"),R(793,460,228,25),14);
                string pad=activePadKind==PadKind.None?"pad_none":activePadKind==PadKind.Xbox?"pad_xbox":"pad_sony";
                Caption(g,T.Get(pad),R(780,482,251,22),13);
                ActionArea(g,R(779,458,246,48),About,gameDir);
                Caption(g,T.Get("i_patch"),R(529,511,505,21),12,0xe4cfbe);
                Caption(g,T.Get("i_thirdparty"),R(524,532,515,21),11,0xe4cfbe);
            }
            var reset=R(538,592,132,39);
            var apply=R(889,592,135,39);
            PaintBox(g,reset,20,0x655f70,0x393440,0xd3c6b7,true);
            PaintBox(g,apply,20,0xc17b4b,0x8e4524,0xe9b17d,true);
            Caption(g,T.Get("defaults"),reset,15);
            Caption(g,T.Get("pad_apply"),apply,15);
            ActionArea(g,reset,ResetPage);
            ActionArea(g,apply,SaveAndApply,"F5");
            var status=R(671,589,217,46);
            if(statusMessage!=null) Caption(g,statusMessage,status,14,0xffdda3);
            else if(pendingUpdate!=null || updateBusy) {
                Caption(g,pendingUpdate!=null&&!updateBusy?T.Get("i_upd_avail",pendingUpdate.Version):updateText,status,14,0xffce80);
                ActionArea(g,status,()=>SelectPage(5));
            } else if(cur==5 && updateChecked) Caption(g,T.Get("st_latest"),status,14);
            if(activePadKind!=PadKind.None) {
                int x=39;
                foreach(string key in new[]{"lb","rb","y","b","a"}) {
                    x+=GlyphIcon.Draw(g,x,626,key,activePadKind)+3;
                    if(key=="lb")continue;
                    string tag=key=="rb"?"pad_page":key=="y"?"pad_apply":key=="b"?"pad_close":"pad_select";
                    int width=key=="y"?95:key=="b"?77:60;
                    Caption(g,T.Get(tag),R(x,624,width,24),13,0xffefd6,"Trebuchet MS",false,StringAlignment.Near);
                    x+=width;
                }
                GlyphIcon.Draw(g,352,562,"start",activePadKind);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered=RectangleF.Empty;
            tip.Hide(this);
            shownTip=null;
            Invalidate();
            base.OnMouseLeave(e);
        }
    }
}
