// Etkin kuralları değiştirmeden taslağı doğrula. PAC ve proxy yeni listeyi aynı açılışta alır.
sealed class ListePenceresi : Form
{
    public ListePenceresi(Form ana, bool koyu, Siteler.Taslak taslak)
    {
        Text = Dil.Sec("Site listesi", "Site list");
        Icon = ana.Icon;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleDimensions = new SizeF(96,96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = ana.Font;
        ClientSize = new Size(490,498);
        MinimumSize = new Size(480,449);
        MinimizeBox = false;
        MaximizeBox = false;
        Padding = new Padding(22,16,22,18);
        Color R(int a,int b) => Manzara.Karistir(a,b,koyu ? 1 : 0);
        Color uyari = default;
        var duzen = new TableLayoutPanel {
            ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        duzen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach (int satir in new[] { 0,1,2,3,4,5 })
            duzen.RowStyles.Add(satir == 3 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.AutoSize));
        Label Satir(string yazi) => new() {
            AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0,0,0,9), Text = yazi,
            UseMnemonic = false
        };
        var baslik = Satir(taslak.Ozel ? Dil.Sec("Özel liste", "Custom list") : Dil.Sec("Gömülü liste", "Built-in list"));
        baslik.Font = new Font(Font.FontFamily,14,FontStyle.Bold);
        var bilgi = Satir(Dil.Sec("Her satıra bir alan adı yaz. Alt alan adları da dahildir.\nDeğişiklikler Lite’ı yeniden açınca uygulanır.", "Enter one domain per line. Subdomains are included.\nChanges take effect the next time you open Lite."));
        var konum = new TextBox {
            Name = "konum", AccessibleName = Dil.Sec("Özel liste dosyasının konumu", "Custom site list location"), Text = taslak.Yol,
            ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill,
            Margin = new Padding(0,0,0,10), TabIndex = 1
        };
        var kutu = new TextBox {
            Name = "alanlar",
            AccessibleName = Dil.Sec("Alan adları", "Domains"), Multiline = true, AcceptsReturn = true, WordWrap = true,
            MaxLength = 0, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
            Font = new Font("Consolas",10.5f), Margin = Padding.Empty,
            BorderStyle = BorderStyle.FixedSingle,
            Text = taslak.Ozel ? taslak.Metin : string.Join(Environment.NewLine,Siteler.Varsayilan)
        };
        var sonuc = Satir("");
        sonuc.Margin = new Padding(0,10,0,14);
        Button Dugme(string kimlik, string ad) => new LiteDugme {
            Name = kimlik, Text = ad, Width = 108, Height = 36, Margin = new Padding(8,0,0,0)
        };
        var kaydet = Dugme("kaydet", Dil.Sec("Kaydet", "Save"));
        var vazgec = Dugme("vazgec", Dil.Sec("Vazgeç", "Cancel"));
        void Renkler()
        {
            // Ana pencere geçişin ortasında olabilir. Hedef temayı tek karede uygula.
            bool kontrast = SystemInformation.HighContrast;
            BackColor = vazgec.BackColor = konum.BackColor = kontrast ? SystemColors.Window : R(0xfdfdfb,0x15232c);
            ForeColor = vazgec.ForeColor = konum.ForeColor = kutu.ForeColor = kontrast ? SystemColors.WindowText : R(0x172f30,0xedf4f5);
            kutu.BackColor = kontrast ? SystemColors.Window : R(0xf3f7f5,0x1a303b);
            uyari = kontrast ? ForeColor : R(0x923a13,0xffc7a3);
            kaydet.BackColor = kaydet.FlatAppearance.BorderColor = kontrast ? SystemColors.Highlight : R(0x105948,0x8cd6bd);
            kaydet.ForeColor = kontrast ? SystemColors.HighlightText : BackColor;
            vazgec.FlatAppearance.BorderColor = kontrast ? ForeColor : R(0xcddbd6,0x526c77);
        }
        Renkler();
        vazgec.DialogResult = DialogResult.Cancel;
        CancelButton = vazgec;
        var alt = new FlowLayoutPanel {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty
        };
        alt.Controls.AddRange([kaydet,vazgec]);
        duzen.Controls.Add(baslik,0,0);
        duzen.Controls.Add(bilgi,0,1);
        duzen.Controls.Add(konum,0,2);
        duzen.Controls.Add(new MetinAlani(kutu) { Dock = DockStyle.Fill, TabIndex = 0 },0,3);
        duzen.Controls.Add(sonuc,0,4);
        duzen.Controls.Add(alt,0,5);
        Controls.Add(duzen);
        FormClosed += (_,_) => { kutu.Font.Dispose(); baslik.Font.Dispose(); };

        string ilk = kutu.Text;
        bool tumu = false;
        void Dogrula()
        {
            try
            {
                var liste = Siteler.Ayikla(kutu.Text, Dil.Sec("Liste", "List"));
                tumu = liste.Adlar.Contains("*");
                sonuc.ForeColor = tumu ? uyari : ForeColor;
                sonuc.Text = tumu ? Dil.Sec("Yıldız (*) tüm uygun alan adlarını kapsar.", "The wildcard (*) includes all eligible domains.") :
                    Dil.AlanSayisi(liste.Adlar.Length) + (liste.Tekrar == 0 ? "" : string.Format(Dil.Sec("   ·   {0} tekrar atlanacak", "   ·   duplicates skipped: {0}"), liste.Tekrar));
                kaydet.Enabled = ilk != kutu.Text;
            }
            catch (IOException e)
            {
                sonuc.ForeColor = uyari;
                sonuc.Text = e.Message;
                kaydet.Enabled = false;
            }
        }
        Shown += (_,_) => kutu.Focus();
        SystemColorsChanged += (_,_) => { Renkler(); Dogrula(); };
        kutu.TextChanged += (_,_) => Dogrula();
        Dogrula();
        Shown += (_,_) => { kutu.Focus(); kutu.Select(0,0); };
        kaydet.Click += (_,_) =>
        {
            if (tumu && MessageBox.Show(this,
                Dil.Sec("Yıldız (*) listedeki sitelerle sınırlamayı kaldırır. Tüm uygun alan adları Lite üzerinden yönlendirilsin mi?", "The wildcard (*) removes the site list restriction. Route all eligible domains through Lite?"),
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;
            try
            {
                taslak.Kaydet(kutu.Text,tumu);
                DialogResult = DialogResult.OK;
            }
            catch (Exception e) when (KurulumIslemi.Beklenen(e) || e is System.Text.DecoderFallbackException)
            {
                MessageBox.Show(this, e.Message, Dil.Sec("Liste kaydedilemedi", "Could not save the list"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
    }
}
