using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Tek çizim yüzeyi. Yalnızca tema veya bariyer hareket ederken kare üretir.
sealed class Manzara : Control
{
    readonly System.Windows.Forms.Timer saat = new() { Interval = 10 };
    Bitmap? gun, aksam, gece;
    readonly Font baslik = new("Segoe UI", 27, FontStyle.Bold, GraphicsUnit.Pixel);
    readonly Font kucuk = new("Segoe UI", 20, FontStyle.Bold, GraphicsUnit.Pixel);
    internal static Font AciklamaFontu() => new("Segoe UI Semibold", 15, FontStyle.Regular, GraphicsUnit.Pixel);
    readonly Font metin = AciklamaFontu();
    float faz, hedef, kol, kapali;
    public event Action? TemaIstegi;
    float govde;
    public event Action<float>? GovdeKaresi;
    void GovdeyiBoya(float yeni)
    {
        if (govde == yeni) return;
        govde = yeni;
        GovdeKaresi?.Invoke(yeni*yeni*(3-2*yeni));
    }
    bool uzerinde, basildi, bosluk;
    static readonly Rectangle KontrastAlani = new(278, 14, 164, 40);
    internal static Rectangle TemaAlani(Size alan, bool kontrast)
    {
        var r = kontrast ? KontrastAlani : new Rectangle(284, 0, 78, 69);
        return new(r.X*alan.Width/510, r.Y*alan.Height/139, r.Width*alan.Width/510, r.Height*alan.Height/139);
    }
    bool Temada(Point nokta) => SystemInformation.HighContrast
        ? TemaAlani(ClientSize, true).Contains(nokta) : Hedefte(nokta, ClientSize);
    string TemaAdi => hedef == 1 ? Dil.Sec("Gündüze geç", "Switch to day") : Dil.Sec("Geceye geç", "Switch to night");

    // Çizimle aynı 510 × 139 mantıksal koordinatları kullanır. İki tema için aynı hedef.
    internal static bool Hedefte(Point p, Size alan)
    {
        if (alan.Width <= 0 || alan.Height <= 0 || p.X < 0 || p.Y < 0) return false;
        float x = (510f*p.X/alan.Width-323)/39, y = (139f*p.Y/alan.Height-33)/36;
        return x*x+y*y <= 1;
    }

    sealed class TemaErisimi(Manzara sahibi) : ControlAccessibleObject(sahibi)
    {
        public override string DefaultAction => sahibi.TemaAdi;
        public override void DoDefaultAction() => sahibi.Degistir();
        public override Rectangle Bounds => sahibi.RectangleToScreen(
            TemaAlani(sahibi.ClientSize, SystemInformation.HighContrast));
    }
    protected override AccessibleObject CreateAccessibilityInstance() => new TemaErisimi(this);
    void Degistir()
    {
        if (IsDisposed || !Enabled || !Visible) return;
        if (InvokeRequired) { BeginInvoke(Degistir); return; }
        TemaIstegi?.Invoke();
    }
    void Erisim()
    {
        AccessibleName = Baslik + ". " + Aciklama + ". " + TemaAdi;
    }
    void Uzerinde(bool deger)
    {
        if (uzerinde == deger) return;
        uzerinde = deger;
        Cursor = deger ? Cursors.Hand : Cursors.Default;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Uzerinde(Temada(e.Location));
    }
    protected override void OnMouseLeave(EventArgs e) { Uzerinde(false); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        basildi = e.Button == MouseButtons.Left && Temada(e.Location);
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        bool iste = basildi && e.Button == MouseButtons.Left && Temada(e.Location);
        basildi = false;
        if (iste) Degistir();
    }
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Enter) { Degistir(); return true; }
        return base.ProcessDialogKey(keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyData == Keys.Space && !e.Handled) { bosluk = true; e.Handled = true; }
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.KeyCode != Keys.Space) return;
        bool iste = bosluk && e.KeyData == Keys.Space && !e.Handled;
        bosluk = false;
        if (iste) { Degistir(); e.Handled = true; }
    }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { bosluk = false; base.OnLostFocus(e); Invalidate(); }
    bool sabah;
    float hiz;
    long son;
    Yonlendirme durum;
    string kapsam;
    internal void DilDegisti(string bilgi)
    {
        kapsam = bilgi;
        Erisim();
        Invalidate();
    }
    internal event Action? GokDegisti;

    static Bitmap Oku(string ad)
    {
        using var akis = typeof(Manzara).Assembly.GetManifestResourceStream(ad + ".png")!;
        using var bmp = new Bitmap(akis);
        return bmp.Clone(new Rectangle(Point.Empty, bmp.Size), PixelFormat.Format32bppPArgb);
    }

    public Manzara(bool koyu, string kapsam, Yonlendirme ilk)
    {
        this.kapsam = kapsam;
        Size = new(510, 139);
        Margin = Padding.Empty;
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleRole = AccessibleRole.PushButton;
        SetStyle(ControlStyles.Selectable, true);
        TabStop = true;
        govde = hedef = faz = koyu ? 1 : 0;
        Durum(ilk);
        kol = kapali;
        saat.Tick += (_, _) => Adim();
    }

    public void Tema(bool koyu)
    {
        if (koyu == (hedef == 1)) return;
        if (hiz == 0) sabah = faz == 1;
        hedef = koyu ? 1 : 0;
        // Daima ileri. Art arda tıklanınca yalnız son seçimi tut, tur biriktirme.
        float kalan = (sabah ? faz : 1-faz) + (sabah == koyu ? 1 : 0);
        hiz = Math.Max(1, kalan) / 2600;
        Erisim();
        Baslat();
    }

    string Baslik => durum switch {
        Yonlendirme.Etkin => Dil.Sec("Geçit açık", "Gateway active"),
        Yonlendirme.Degisti => Dil.Sec("Yönlendirme değişti", "Routing changed"),
        Yonlendirme.Deneme => Dil.Sec("Deneme modu", "Test mode"),
        _ => Dil.Sec("Durum belirsiz", "Status unknown")
    };
    string Aciklama => durum == Yonlendirme.Etkin ? kapsam :
        (durum == Yonlendirme.Deneme ? Dil.Sec("Windows ayarı değişmedi.", "Windows settings unchanged.") : Dil.Sec("Yerel proxy hâlâ çalışıyor.", "Local proxy is still running.")) + "\n" + kapsam;

    public void Durum(Yonlendirme yeni)
    {
        if (durum == yeni && AccessibleName != null) return;
        durum = yeni;
        Erisim();
        kapali = yeni == Yonlendirme.Etkin ? 0 : 1;
        Baslat();
        Invalidate();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool AnimasyonAyari(uint soru, uint tut, out int etkin, uint bayrak);

    internal static bool HareketAcik() => !SystemInformation.HighContrast &&
        (AnimasyonAyari(0x1042, 0, out int etkin, 0) ? etkin != 0 : SystemInformation.IsMenuAnimationEnabled);

    void Baslat()
    {
        if (!Visible || !IsHandleCreated || !HareketAcik())
        {
            Bitir();
            return;
        }
        if (saat.Enabled || (hiz == 0 && kol == kapali && govde == hedef)) return;
        son = System.Diagnostics.Stopwatch.GetTimestamp();
        saat.Start();
    }

    public void Bitir()
    {
        saat.Stop();
        hiz = 0;
        faz = hedef;
        GokDegisti?.Invoke();
        GovdeyiBoya(hedef);
        kol = kapali;
        Invalidate();
    }
    public void Gizlendi()
    {
        Bitir();
        Birak();
    }

    void Birak()
    {
        gun?.Dispose(); gun = null;
        aksam?.Dispose(); aksam = null;
        gece?.Dispose(); gece = null;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) Gizlendi();
        base.OnVisibleChanged(e);
    }
    static float Yaklas(float a, float b, float adim) => a + Math.Clamp(b-a, -adim, adim);
    void DonguyuIlerlet(float ms)
    {
        if (hiz == 0 || ms <= 0) return;
        float adim = ms * hiz;
        float kalan = sabah ? faz : 1-faz;
        if (adim >= kalan)
        {
            faz = sabah ? 0 : 1;
            if (faz == hedef) { hiz = 0; return; }
            sabah = !sabah;
            adim -= kalan;
        }
        faz = Yaklas(faz, sabah ? 0 : 1, adim);
        if (faz == (sabah ? 0 : 1) && faz == hedef) hiz = 0;
    }
    void Adim()
    {
        if (!Visible) { Bitir(); return; }
        long simdi = System.Diagnostics.Stopwatch.GetTimestamp();
        float ms = (float)System.Diagnostics.Stopwatch.GetElapsedTime(son,simdi).TotalMilliseconds;
        son = simdi;
        bool hareket = hiz != 0;
        DonguyuIlerlet(ms);
        if (hareket) GokDegisti?.Invoke();
        GovdeyiBoya(Yaklas(govde, hedef, ms/500));
        kol = Yaklas(kol, kapali, ms/490);
        if (hiz == 0 && kol == kapali && govde == hedef) saat.Stop();
        Invalidate();
    }
    static Color R(int rgb) => Color.FromArgb(unchecked((int)0xff000000) | rgb);
    internal static Color Karistir(int x, int y, float t)
    {
        Color a=R(x), b=R(y);
        int Ara(int u,int v) => (int)MathF.Round(u+(v-u)*t);
        return Color.FromArgb(Ara(a.R,b.R),Ara(a.G,b.G),Ara(a.B,b.B));
    }
    static readonly (float t,int ust,int orta,int ufuk,int alt)[] aksamRengi = [
        (0,0xc6e1df,0xe5eee0,0xfaf2d9,0xffe7b1),
        (.22f,0xedb69e,0xffce9e,0xffdf9f,0xfff0b6),
        (.36f,0xb26e87,0xf38676,0xffa360,0xffdb81),
        (.445f,0x8c536f,0xe56264,0xff8757,0xffd57a),
        (.56f,0x383462,0x78416d,0xc85e68,0xffaf64),
        (.68f,0x252c52,0x4b426c,0x9f596f,0xff9f6e),
        (.84f,0x142440,0x263c5b,0x4e5274,0xbf7780),
        (1,0x0e1e36,0x192f4b,0x264562,0x496479)];
    static readonly (float t,int ust,int orta,int ufuk,int alt)[] sabahRengi = [
        aksamRengi[0], (.25f,0xadcdd8,0xffc7a6,0xffda8f,0xfff0bd),
        (.42f,0x907ea4,0xf59b91,0xffaf73,0xffe7a4),
        (.54f,0x695482,0xc5748a,0xff906b,0xffda88),
        (.69f,0x2f3862,0x695982,0xb16b87,0xffab76),
        (.84f,0x192945,0x353d67,0x5d5b80,0xc77d88), aksamRengi[^1]];
    static readonly Point[] yildizlar = [new(18,13),new(67,21),new(128,11),new(201,19),new(252,32),
        new(280,17),new(266,62),new(225,54),new(227,8),new(325,9),new(348,29),new(408,11),new(380,32),
        new(453,18),new(490,7),new(132,104),new(183,102),new(244,83),new(296,35),new(390,19),new(421,33),new(285,46)];
    static readonly PointF[][] pariltilar = [
        [new(263,43),new(263.8f,45.6f),new(266.1f,46.3f),new(263.8f,46.9f),
         new(263,49.7f),new(262.3f,46.9f),new(260,46.3f),new(262.3f,45.6f)],
        [new(360,12),new(360.6f,14.2f),new(362.5f,14.7f),new(360.6f,15.3f),
         new(360,17.8f),new(359.4f,15.3f),new(357.5f,14.7f),new(359.4f,14.2f)]
    ];
    static float Yumusak(float t) => t*t*(3-2*t);
    float Gecis(float a,float b) => Math.Clamp((faz-a)/(b-a),0,1);
    // İnce, yatay bulutlar. Noktalar sabit, yalnızca renk ve opaklık değişir.
    static readonly PointF[][] bulutlar = [
        [new(257,51),new(268,50.2f),new(278,49.75f),new(286,49.7f),new(294,50),new(308,51)],
        [new(278,46),new(287,45),new(307,46)],
        [new(362,28),new(382,27),new(408,28),new(397,29),new(374,29)],
        [new(346,33),new(354,32),new(376,33)],
        [new(43,19),new(72,17),new(107,19)],
        [new(92,23),new(101,22),new(118,23)],
        [new(174,27),new(211,25),new(226,27)],
        [new(200,31),new(211,30),new(241,30),new(223,31)],
        [new(400,46),new(417,45),new(435,46)]
    ];
    void Bulutlar(Graphics g)
    {
        if (faz >= .76f) return;
        var renk = Karistir(0xfffdf0,0xff9563,Gecis(.14f,.54f));
        int alfa = (int)(235*(1-Gecis(.39f,.76f)));
        using var yakin = new SolidBrush(Color.FromArgb(alfa,renk));
        using var uzak = new SolidBrush(Color.FromArgb(alfa*68/100,renk));
        for (int i=0; i<bulutlar.Length; i++)
            g.FillPolygon(i<4 ? yakin : uzak, bulutlar[i]);
    }
    internal (Color Ust, Color Orta, Color Ufuk, Color Alt) GokRenkleri()
    {
        var d = sabah ? sabahRengi : aksamRengi;
        int i=1;
        while (i<d.Length-1 && faz>d[i].t) i++;
        var a=d[i-1]; var b=d[i];
        float t=Gecis(a.t,b.t);
        return (Karistir(a.ust,b.ust,t), Karistir(a.orta,b.orta,t),
            Karistir(a.ufuk,b.ufuk,t), Karistir(a.alt,b.alt,t));
    }

    void Gok(Graphics g)
    {
        var palet = GokRenkleri();
        using var gok=new LinearGradientBrush(new Point(0,-1),new Point(0,140),Color.White,Color.Black)
        {
            InterpolationColors=new ColorBlend {
                Colors=[palet.Ust, palet.Orta, palet.Ufuk, palet.Alt],
                Positions=[0,.27f,.53f,1] }
        };
        g.FillRectangle(gok,0,0,510,139);
        const float ivme=.25f;
        float yay = faz<ivme ? faz*faz/(2*ivme) : faz>1-ivme ? 1-ivme-(1-faz)*(1-faz)/(2*ivme) : faz-ivme/2;
        float aci=(sabah?-1:1)*MathF.PI*yay/(1-ivme);
        float x=82*MathF.Sin(aci), y=82*MathF.Cos(aci);
        if (faz>.5f)
        {
            var eski = g.Save();
            using var ayAlani=new GraphicsPath();
            ayAlani.AddEllipse(323-x-21,115+y-21,42,42);
            g.SetClip(ayAlani,CombineMode.Exclude);
            var ton=R(0xe2eced);
            float isik=Gecis(.5f,.93f);
            using var beyaz=new SolidBrush(Color.FromArgb((int)(255*isik),ton));
            foreach (var sekil in pariltilar) g.FillPolygon(beyaz,sekil);
            ReadOnlySpan<float> boy=[.5f,.85f,.67f];
            ReadOnlySpan<int> parlaklik=[250,184,140,207];
            for (int s=0;s<yildizlar.Length;s++)
            {
                var p=yildizlar[s];
                float r=boy[s%boy.Length];
                beyaz.Color=Color.FromArgb((int)(parlaklik[s%parlaklik.Length]*isik),ton);
                g.FillEllipse(beyaz,p.X-r,p.Y-r,r*2,r*2);
            }
            g.Restore(eski);
        }
        var once=g.Save();
        bool ay=faz>.5f;
        g.TranslateTransform(323+(ay?-x:x),115+(ay?y:-y));
        float cap=ay?96:123;
        using var daire=new GraphicsPath();
        daire.AddEllipse(-cap/2,-cap/2,cap,cap);
        using var hale=new PathGradientBrush(daire) {
            CenterColor=ay?Color.FromArgb(70,158,205,236):Color.FromArgb(100,255,208,115),
            SurroundColors=[Color.Transparent] };
        g.FillPath(hale,daire);
        if (ay)
        {
            g.RotateTransform(-31-x*.29f);
            using var hilal=new GraphicsPath();
            float uc=MathF.Acos(6.5f/21)*180/MathF.PI;
            hilal.AddArc(-21,-21,42,42,-uc,2*uc-360);
            hilal.AddArc(-8,-21,42,42,180-uc,2*uc);
            hilal.CloseFigure();
            using var renk=new SolidBrush(R(0xfff0c3));
            g.FillPath(renk,hilal);
        }
        else
        {
            using var renk=new LinearGradientBrush(new Point(0,-24),new Point(0,24),
                Karistir(0xf9b24a,0xfffbd0,Gecis(.06f,.3f)),Karistir(0xf9b24a,0xffcc65,Gecis(.06f,.3f)));
            g.FillEllipse(renk,-23,-23,46,46);
        }
        g.Restore(once);
        Bulutlar(g);
        if(faz<.42f)
        {
            using var kalem=new Pen(Color.FromArgb((int)(232*(1-Gecis(.14f,.42f))),R(0x33554f)),1.4f);
            foreach(var p in new Point[]{new(193,27),new(216,18),new(237,8)})
            {
                g.DrawBezier(kalem,p.X,p.Y,p.X+2,p.Y-1,p.X+5,p.Y,p.X+7,p.Y+2);
                g.DrawBezier(kalem,p.X+7,p.Y+2,p.X+8,p.Y-1,p.X+10,p.Y-4,p.X+14,p.Y-4);
            }
        }
    }

    static void Katman(Graphics g, Bitmap bmp, float oran)
    {
        if(oran<=0) return;
        var r=new Rectangle(0,0,510,139);
        using var ayar=new ImageAttributes();
        ayar.SetWrapMode(WrapMode.TileFlipXY);
        if(oran<1) ayar.SetColorMatrix(new ColorMatrix { Matrix33=oran });
        g.DrawImage(bmp,r,0,0,bmp.Width,bmp.Height,GraphicsUnit.Pixel,ayar);
    }
    void Bariyer(Graphics g)
    {
        using var altin=new SolidBrush(R(0xe4b25e));
        using var direk=new SolidBrush(R(0x183737));
        g.FillRectangle(direk,364,103,4,13);
        g.FillRectangle(altin,362,104,8,2);
        g.FillRectangle(direk,434,102,6,14);
        var once=g.Save();
        g.TranslateTransform(437,103);
        g.RotateTransform(86*(1-kol*kol*(3-2*kol)));
        g.FillRectangle(Brushes.Cornsilk,-74,-3,76,6);
        using var serit=new SolidBrush(R(0xc56a29));
        for(int x=-73;x<=-6;x+=12)
            g.FillPolygon(serit,new Point[]{new(x,3),new(x+3,-3),new(x+9,-3),new(x+6,3)});
        using var kenar=new Pen(R(0x613f27),1);
        g.DrawRectangle(kenar,-74,-3,76,6);
        g.Restore(once);
        g.FillRectangle(altin,432,98,10,12);
        g.FillEllipse(direk,434,101,6,6);
        g.FillEllipse(Brushes.Cornsilk,436,103,2,2);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;
        g.ScaleTransform(Width/510f,Height/139f);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.InterpolationMode=InterpolationMode.HighQualityBilinear;
        // Yazının zemini ve rengi bu noktanın çevresinde birlikte koyulaşır. Kısa tutulursa geçiş takılmış gibi görünür.
        float esik = sabah ? .57f : .49f;
        if(!SystemInformation.HighContrast)
        {
            Gok(g);
            // Başlangıçta tepsi için hiçbir bitmap çözme. Durgun sahnede tek katman yeter.
            if (faz == 0) Katman(g, gun ??= Oku("Gunduz"), 1);
            else if (faz == 1) Katman(g, gece ??= Oku("Gece"), 1);
            else if (faz < .5f)
            {
                Katman(g, gun ??= Oku("Gunduz"), 1);
                Katman(g, aksam ??= Oku("Aksam"), 2*faz);
            }
            else
            {
                Katman(g, aksam ??= Oku("Aksam"), 1);
                Katman(g, gece ??= Oku("Gece"), 2*faz-1);
            }
            Bariyer(g);
            if(faz > esik-.14f && faz<.9f)
            {
                // Tek yüzey: ayrı yarı saydam dikdörtgenler ölçeklenince ek yeri belli olur.
                var ton = R(0x211938);
                var sol = Color.FromArgb((int)(150*Yumusak(Gecis(esik-.14f,esik+.06f))*(1-Gecis(.65f,.9f))), ton);
                using var golge = new LinearGradientBrush(new Point(-1,0),new Point(511,0),sol,ton)
                {
                    InterpolationColors = new ColorBlend {
                        Colors = [sol,sol,Color.FromArgb(0,ton),Color.FromArgb(0,ton)],
                        Positions = [0,171f/512,307f/512,1] }
                };
                g.FillRectangle(golge,0,0,510,139);
            }
        }
        else g.Clear(SystemColors.Window);
        var renk=SystemInformation.HighContrast?SystemColors.WindowText:
            Karistir(durum==Yonlendirme.Degisti?0x63300b:0x113e38,0xfff8ed,Yumusak(Gecis(esik-.03f,esik+.03f)));
        using var firca=new SolidBrush(renk);
        g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var yazi = Aciklama;
        // Üç satır gerektiğinde başlığı kuşların altında, son satırı ufkun üstünde tut.
        bool uzun = g.MeasureString(yazi, metin, 249).Height > 2.1f * metin.GetHeight(g);
        g.DrawString(Baslik,uzun || durum==Yonlendirme.Degisti ? kucuk : baslik,firca,19,uzun ? 25 : 30);
        g.DrawString(yazi,metin,firca,new RectangleF(21,uzun ? 49 : 65,249,70));
        if (SystemInformation.HighContrast)
            g.DrawString(TemaAdi, metin, firca, KontrastAlani.X + 6, KontrastAlani.Y + 10);
        if (Focused && ShowFocusCues)
        {
            using var odak = new Pen(renk, 1.5f);
            if (SystemInformation.HighContrast) g.DrawRectangle(odak, KontrastAlani);
            else g.DrawLine(odak, 310, 62, 336, 62);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            saat.Dispose();
            Birak();
            baslik.Dispose(); kucuk.Dispose(); metin.Dispose();
        }
        base.Dispose(disposing);
    }
}

// Yalnızca panel hareket ederken yaşar. Ekranın hızını her geçişte yeniden al.
// Windows zamanlayıcısının sistem genelindeki çözünürlüğünü değiştirme.
static class KareSaati
{
    [DllImport("gdi32.dll", EntryPoint = "CreateDCW", CharSet = CharSet.Unicode)]
    static extern nint CreateDC(string driver, string device, nint output, nint mode);
    [DllImport("gdi32.dll")]
    static extern int GetDeviceCaps(nint dc, int index);
    [DllImport("gdi32.dll")]
    static extern bool DeleteDC(nint dc);
    [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW")]
    static extern SafeWaitHandle CreateWaitableTimerEx(nint attributes, nint name, uint flags, uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period, nint callback, nint arg, bool resume);
    [DllImport("kernel32.dll")]
    static extern uint WaitForSingleObject(SafeWaitHandle timer, uint milliseconds);

    internal static int Sinirla(int hz) => hz < 24 ? 60 : Math.Min(hz, 240);
    internal static int Frekans(Control pencere)
    {
        const int Vrefresh = 116;
        nint dc = CreateDC("DISPLAY", Screen.FromControl(pencere).DeviceName, 0, 0);
        if (dc == 0) return 60;
        try { return Sinirla(GetDeviceCaps(dc, Vrefresh)); }
        finally { DeleteDC(dc); }
    }

    // Geciken kareyi telafi etmek için eski kareleri art arda gönderme.
    internal static double Sonraki(double ms, int hz) => (Math.Floor(ms * hz / 1000 + 1e-9) + 1) * 1000 / hz;

    internal static SafeWaitHandle Ac() =>
        CreateWaitableTimerEx(0, 0, 2, 0x100002); // HIGH_RESOLUTION, SYNCHRONIZE | TIMER_MODIFY_STATE

    internal static bool Bekle(SafeWaitHandle saat, long baslangic, double hedefMs)
    {
        double kalan = hedefMs - Stopwatch.GetElapsedTime(baslangic).TotalMilliseconds;
        if (kalan <= 0) return true;
        long sure = -Math.Max(1, (long)(kalan * TimeSpan.TicksPerMillisecond));
        return SetWaitableTimer(saat, ref sure, 0, 0, 0, false) && WaitForSingleObject(saat, 80) == 0;
    }
}

// İçeriği sıkıştırmadan kırpar. Üst boşluk da panelle birlikte hareket eder.
sealed class AyrintiPaneli : Panel
{
    readonly FlowLayoutPanel icerik = new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = false, FlowDirection = FlowDirection.TopDown, Margin = Padding.Empty
    };
    internal Action<int>? BoyDegistir;
    internal Func<SafeWaitHandle> SaatAc = KareSaati.Ac;
    int hedef, nesil;
    float aciklik;
    public event Action<float>? Gecis;
    void Konum(float oran)
    {
        if (oran == aciklik) return;
        aciklik = oran;
        Gecis?.Invoke(oran);
    }

    public AyrintiPaneli(params Control[] denetimler)
    {
        Margin = Padding.Empty;
        Size = new Size(466, 0);
        Visible = false;
        DoubleBuffered = true;
        icerik.Controls.AddRange(denetimler);
        Controls.Add(icerik);
    }

    public void Ayarla(bool ac, bool hareket)
    {
        if (ac) Visible = true;
        icerik.Top = LogicalToDeviceUnits(8);
        icerik.PerformLayout();
        hedef = ac ? icerik.Top + icerik.GetPreferredSize(Size.Empty).Height : 0;
        if (!hareket || !IsHandleCreated || !Visible || !Manzara.HareketAcik() || hedef == Height)
        {
            Bitir();
            return;
        }
        Oynat(++nesil, KareSaati.Frekans(this));
    }

    // UI iş parçacığı beklemez. Bir seferde en fazla tek kare beklenir.
    // Ters yöne tıklama, gizleme veya kapanış eski geçişi geçersiz kılar.
    async void Oynat(int tur, int hz)
    {
        int bas = Height;
        float ilk = aciklik, son = hedef > 0 ? 1 : 0;
        double sure = ilk == son ? 165 : Math.Max(65, 165 * Math.Abs(son - ilk));
        using var saat = SaatAc();
        bool hassas = !saat.IsInvalid;
        long zaman = Stopwatch.GetTimestamp();
        double Gecen() => Stopwatch.GetElapsedTime(zaman).TotalMilliseconds;
        while (tur == nesil)
        {
            double sonraki = Math.Min(sure, KareSaati.Sonraki(Gecen(), hz));
            if (hassas) hassas = await Task.Run(() => KareSaati.Bekle(saat, zaman, sonraki));
            if (tur != nesil) return;
            if (!hassas) await Task.Delay(Math.Max(1, (int)Math.Ceiling(sonraki - Gecen())));
            if (tur != nesil) return;
            double t = Gecen() / sure;
            if (t >= 1 || !Visible || !IsHandleCreated) { Bitir(); return; }
            float oran = (float)(t * t * (3 - 2 * t));
            int boy = bas + (int)Math.Round((hedef - bas) * oran);
            if (boy != Height)
            {
                if (BoyDegistir != null) BoyDegistir(boy);
                else Height = boy;
            }
            if (tur == nesil) Konum(ilk + (son - ilk) * oran);
        }
    }

    public void Bitir()
    {
        nesil++;
        bool yerlesim = Height == hedef && hedef > 0;
        Height = hedef;
        if (yerlesim) Parent?.PerformLayout();
        Konum(hedef > 0 ? 1 : 0);
        if (hedef == 0) Visible = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) nesil++;
        base.Dispose(disposing);
    }
}
