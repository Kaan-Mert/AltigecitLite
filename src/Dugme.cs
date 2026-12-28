using System.Drawing.Drawing2D;

enum Isaret { Yok, Ac, Liste, Yardim, Panel, Dunya }

// Düğmenin ve sekmenin Windows klavye/erişilebilirlik davranışı korunur.
// Zamanlayıcı yalnızca imleç girip çıkarken çalışır.
sealed class Tepki
{
    readonly Control sahip;
    System.Windows.Forms.Timer? saat;
    bool icerde, fare, tus;
    long son;
    float vurgu, konum;
    bool acik;
    public Tepki(Control denetim)
    {
        sahip = denetim;
        sahip.Cursor = Cursors.Hand;
        if (sahip is CheckBox kutu)
            kutu.CheckedChanged += (_,_) =>
            {
                acik=kutu.Checked;
                if (sahip.Visible && sahip.IsHandleCreated && sahip.Enabled) Ilerlet();
                else Sifirla();
            };
        sahip.MouseEnter += (_,_) => Gir(true);
        sahip.MouseLeave += (_,_) => Gir(false);
        sahip.MouseDown += (_,e) => { if (e.Button == MouseButtons.Left) { fare=true; sahip.Invalidate(); } };
        sahip.MouseUp += (_,_) => Birak();
        sahip.MouseCaptureChanged += (_,_) => { if (!sahip.Capture) Birak(); };
        sahip.KeyDown += (_,e) => { if (e.KeyCode == Keys.Space) { tus=true; sahip.Invalidate(); } };
        sahip.KeyUp += (_,_) => Birak();
        sahip.LostFocus += (_,_) => Birak();
        sahip.VisibleChanged += (_,_) => { if (!sahip.Visible) Sifirla(); };
        sahip.EnabledChanged += (_,_) => { if (!sahip.Enabled) Sifirla(); };
        sahip.Disposed += (_,_) => saat?.Dispose();
    }
    void Birak()
    {
        if (!fare && !tus) return;
        fare = tus = false;
        sahip.Invalidate();
    }
    void Sifirla()
    {
        saat?.Stop();
        vurgu=0;
        konum=acik ? 1 : 0;
        icerde=fare=tus=false;
    }
    void Gir(bool giris)
    {
        if (icerde==giris || !sahip.Enabled || !sahip.Visible) return;
        icerde=giris;
        Ilerlet();
    }
    void Ilerlet()
    {
        if (!Manzara.HareketAcik())
        {
            saat?.Stop();
            vurgu=icerde ? 1 : 0;
            konum=acik ? 1 : 0;
            sahip.Invalidate();
            return;
        }
        if (saat==null)
        {
            saat = new() { Interval=15 };
            saat.Tick += (_,_) =>
            {
                long simdi=Environment.TickCount64;
                vurgu=Math.Clamp(vurgu+(simdi-son)/(icerde ? 95f : -125f),0,1);
                konum=Math.Clamp(konum+(simdi-son)/(acik ? 140f : -140f),0,1);
                son=simdi;
                if (vurgu==(icerde ? 1 : 0) && konum==(acik ? 1 : 0)) saat.Stop();
                sahip.Invalidate();
            };
        }
        son=Environment.TickCount64;
        saat.Start();
    }
    static Color Karis(Color a,Color b,float t) => Manzara.Karistir(a.ToArgb(),b.ToArgb(),t);
    public void Anahtar(Graphics g, bool odak)
    {
        var c=sahip;
        float k=c.DeviceDpi/96f;
        var arka=c.BackColor;
        var metin=c.ForeColor;
        bool basili=fare && icerde || tus;
        var renk=arka.GetBrightness()<.5f ? Color.FromArgb(139,220,194) : Color.FromArgb(12,103,83);
        float t=konum*konum*(3-2*konum);
        var ton=Karis(Karis(arka,metin,.64f),renk,t);
        if (!c.Enabled) { metin=Karis(arka,metin,.6f); ton=Karis(arka,ton,.55f); }
        g.Clear(arka);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        float x=1*k,y=(c.Height-18*k)/2;
        using var hat=new GraphicsPath();
        hat.AddArc(x,y,18*k,18*k,90,180);
        hat.AddArc(x+15*k,y,18*k,18*k,270,180);
        hat.CloseFigure();
        using var zemin=new SolidBrush(Karis(Karis(arka,ton,.18f*vurgu),Karis(ton,metin,.16f*vurgu),t));
        using var kenar=new Pen(ton,k);
        g.FillPath(zemin,hat);
        g.DrawPath(kenar,hat);
        float genislik=(basili ? 14 : 11+vurgu)*k;
        float boy=(11+vurgu)*k;
        using var im=new SolidBrush(t>=.5f ? arka : ton);
        g.FillEllipse(im,x+(9+15*t)*k-genislik/2,(c.Height-boy)/2,genislik,boy);
        var alan=c.ClientRectangle;
        alan.X=(int)(44*k);
        alan.Width-=alan.X;
        TextRenderer.DrawText(g,c.Text,c.Font,alan,metin,TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (odak) ControlPaint.DrawFocusRectangle(g,alan,metin,arka);
    }

    public void Ciz(Graphics g, Isaret simge, bool kenar, bool secili, float aciklik, bool odak)
    {
        var c=sahip;
        float k=c.DeviceDpi/96f;
        bool basili=c.Enabled && (tus || fare && icerde);
        float v=basili ? 1 : vurgu;
        var arka=c.Parent?.BackColor ?? SystemColors.Control;
        var yazi=c.ForeColor;
        var fon=c.BackColor;
        bool birincil = simge==Isaret.Ac || (fon!=arka && kenar);
        bool sekme=c is RadioButton;
        bool kontrast=SystemInformation.HighContrast;
        var ton=arka.GetBrightness()<.5f ? Color.FromArgb(139,220,194) : Color.FromArgb(7,104,83);
        if (kontrast)
        {
            fon=icerde || secili ? SystemColors.Highlight : SystemColors.Window;
            yazi=icerde || secili ? SystemColors.HighlightText : SystemColors.WindowText;
            ton=yazi;
        }
        else if (c.Enabled)
        {
            if (birincil)
                fon=Karis(fon,fon.GetBrightness()>.5f ? Color.White : Color.FromArgb(0,180,137),basili ? .12f : v*.34f);
            else fon=Karis(fon,ton,basili ? .23f : v*.13f);
            if (sekme && secili && (arka.GetBrightness() is <.32f or >.69f)) yazi=ton;
        }
        if (!c.Enabled)
        {
            fon=Karis(arka,fon,.42f);
            yazi=kontrast ? SystemColors.GrayText : Karis(arka,c.Parent?.ForeColor ?? yazi,.65f);
        }
        g.Clear(arka);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        float dy=basili ? k : 0;
        var sinir=new RectangleF(.5f*k,dy+.5f*k,c.Width-k,c.Height-k-dy);
        if(sinir.Width<2 || sinir.Height<2) return;
        using var bicim=Kose(sinir,(c.Height>=38*k ? 7 : 5)*k);
        using var zemin=new SolidBrush(fon);
        g.FillPath(zemin,bicim);
        if (kenar || kontrast || odak)
        {
            var cerceve=odak && !birincil ? ton : kontrast ? yazi :
                birincil ? fon : Karis(((Button)c).FlatAppearance.BorderColor,ton,v);
            using var kalem=new Pen(cerceve,odak && (kontrast || !birincil) ? 2*k : k);
            g.DrawPath(kalem,bicim);
        }
        if (odak && birincil && !kontrast) // dış kenar pencerenin renginde kalıyor: odak, düğmenin içinde görünsün
        {
            using var ic=Kose(RectangleF.Inflate(sinir,-3*k,-3*k),4*k);
            using var kalem=new Pen(yazi,1.5f*k);
            g.DrawPath(kalem,ic);
        }
        var alan=c.ClientRectangle;
        alan.Y+=(int)Math.Round(dy);
        var bayrak=TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        int genis=TextRenderer.MeasureText(g,c.Text,c.Font,Size.Empty,TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
        if (simge != Isaret.Yok)
        {
            int bosluk=(int)Math.Round(23*k);
            bool metin=genis+bosluk+10*k<=alan.Width;
            float x=alan.Width/2f, y=alan.Height/2f+dy;
            if(metin) { x-=(genis+bosluk)/2f-7*k; alan.X+=bosluk; alan.Width-=bosluk; }
            if(metin)
            {
                var ilk=g.Save();
                g.TranslateTransform(x,y);
                g.ScaleTransform(k,k);
                using var p=new Pen(yazi,1.55f) { StartCap=LineCap.Round, EndCap=LineCap.Round, LineJoin=LineJoin.Round };
                switch (simge)
                {
                    case Isaret.Ac:
                        g.DrawLines(p,new PointF[]{new(-1,-5),new(-6,-5),new(-6,6),new(5,6),new(5,1)});
                        g.TranslateTransform(v,-v);
                        g.DrawLine(p,-1,1,6,-6);
                        g.DrawLines(p,new PointF[]{new(1,-6),new(6,-6),new(6,-1)});
                        break;
                    case Isaret.Liste:
                        for (int i=-5;i<=5;i+=5) { g.DrawLine(p,-6,i,-5.5f,i); g.DrawLine(p,-2,i,6,i); }
                        break;
                    case Isaret.Dunya:
                        p.Width=1.25f;
                        g.DrawEllipse(p,-7,-7,14,14);
                        g.DrawEllipse(p,-3,-7,6,14);
                        g.DrawLine(p,-7,0,7,0);
                        break;
                    case Isaret.Yardim:
                        g.DrawEllipse(p,-7,-7,14,14);
                        g.DrawBezier(p,-2,-2, -2,-5, 4,-4, 1.5f,-1);
                        g.DrawLine(p,1.5f,-1,0,1);
                        g.DrawLine(p,0,3.6f,0,3.8f);
                        break;
                    case Isaret.Panel:
                        float a=(1-2*aciklik)*2.6f;
                        g.DrawLines(p,new PointF[]{new(-5,-a),new(0,a),new(5,-a)});
                        break;
                }
                g.Restore(ilk);
            }
        }
        TextRenderer.DrawText(g,c.Text,c.Font,alan,yazi,bayrak);
        if (sekme && secili)
        {
            using var cizgi=new Pen(ton,2*k){StartCap=LineCap.Round,EndCap=LineCap.Round};
            g.DrawLine(cizgi,(c.Width-genis)/2f,c.Height-2*k,(c.Width+genis)/2f,c.Height-2*k);
        }
    }

    internal static GraphicsPath Kose(RectangleF sinir,float yariCap)
    {
        var bicim=new GraphicsPath();
        float cap=Math.Min(2*yariCap,Math.Min(sinir.Width,sinir.Height));
        bicim.AddArc(sinir.Left,sinir.Top,cap,cap,180,90);
        bicim.AddArc(sinir.Right-cap,sinir.Top,cap,cap,270,90);
        bicim.AddArc(sinir.Right-cap,sinir.Bottom-cap,cap,cap,0,90);
        bicim.AddArc(sinir.Left,sinir.Bottom-cap,cap,cap,90,90);
        bicim.CloseFigure();
        return bicim;
    }
}

// Metin seçimi, kaydırma ve klavye kısayolları yerel düzenleyicide kalır.
sealed class MetinAlani : Panel
{
    readonly TextBox kutu;
    public MetinAlani(TextBox alan)
    {
        kutu=alan;
        Margin=kutu.Margin;
        Padding=new Padding(10,8,8,8);
        DoubleBuffered=ResizeRedraw=true;
        kutu.BorderStyle=BorderStyle.None;
        kutu.Dock=DockStyle.Fill;
        kutu.BackColorChanged += (_,_)=>Invalidate();
        kutu.GotFocus += (_,_)=>Invalidate();
        kutu.LostFocus += (_,_)=>Invalidate();
        Controls.Add(kutu);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        kutu.Focus();
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        float k=DeviceDpi/96f;
        if(Width<=2*k || Height<=2*k) return;
        var g=e.Graphics;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.PixelOffsetMode=PixelOffsetMode.Half;
        using var cizim=Tepki.Kose(new(k*.5f,k*.5f,Width-k,Height-k),7*k);
        using var boya=new SolidBrush(kutu.BackColor);
        var kenar=SystemInformation.HighContrast ? SystemColors.WindowText : kutu.Focused ?
            (BackColor.GetBrightness()<.5f ? Color.FromArgb(139,220,194) : Color.FromArgb(12,103,83)) :
            Color.FromArgb(42,kutu.ForeColor);
        using var kalem=new Pen(kenar,k);
        g.FillPath(boya,cizim);
        g.DrawPath(kalem,cizim);
    }
}

sealed class LiteAnahtar : CheckBox
{
    readonly Tepki tepki;
    public LiteAnahtar()
    {
        DoubleBuffered=true;
        tepki=new(this);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if(SystemInformation.HighContrast) { base.OnPaint(e); return; }
        tepki.Anahtar(e.Graphics,Focused && ShowFocusCues);
    }
}

sealed class LiteDugme : Button
{
    readonly Tepki tepki;
    internal Isaret Simge;
    internal float Aciklik;
    public LiteDugme()
    {
        FlatStyle=FlatStyle.Flat;
        DoubleBuffered=true;
        tepki=new(this);
    }
    protected override void OnPaint(PaintEventArgs e) =>
        tepki.Ciz(e.Graphics,Simge,FlatAppearance.BorderSize>0,false,Aciklik,Focused && ShowFocusCues);
}

sealed class LiteSekme : RadioButton
{
    readonly Tepki tepki;
    public event Action? Tekrar;
    public LiteSekme()
    {
        DoubleBuffered=true;
        FlatStyle=FlatStyle.Flat;
        Appearance=Appearance.Button;
        tepki=new(this);
    }
    bool odaklaniyor;
    protected override void OnEnter(EventArgs e)
    {
        odaklaniyor=true;
        try { base.OnEnter(e); }
        finally { odaklaniyor=false; }
    }
    protected override void OnClick(EventArgs e)
    {
        bool once=Checked;
        base.OnClick(e);
        if (once && !odaklaniyor) Tekrar?.Invoke();
    }
    protected override void OnPaint(PaintEventArgs e) =>
        tepki.Ciz(e.Graphics,Isaret.Yok,false,Checked,0,Focused && ShowFocusCues);
}
