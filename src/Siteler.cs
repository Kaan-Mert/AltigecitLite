using System.Text.RegularExpressions;

// Liste exe'nin içinde gömülü. Yanında siteler-lite.txt varsa o kullanılır.
static class Siteler
{
    static string Dosya => Path.Combine(AppContext.BaseDirectory, "siteler-lite.txt");

    static string Gomulu()
    {
        using var r = new StreamReader(typeof(Siteler).Assembly.GetManifestResourceStream("siteler-lite.txt")!);
        return r.ReadToEnd();
    }

    public sealed record Liste(string[] Adlar, string Kaynak, int Tekrar)
    {
        public bool GomuluListe { get; init; }
        public string Bilgi => $"{(GomuluListe ? Dil.Sec("Gömülü liste", "Built-in list") : Kaynak)} · {(Adlar.Contains("*") ? Dil.Sec("Tüm uygun alan adları (*)", "All eligible domains (*)") : Dil.AlanSayisi(Adlar.Length))}"
            + (Tekrar > 0 ? string.Format(Dil.Sec(" · {0} tekrar atlandı", " · duplicates skipped: {0}"), Tekrar) : "");
    }

    public static Liste Oku()
    {
        try { return Ayikla(File.ReadAllText(Dosya), "siteler-lite.txt"); }
        catch (FileNotFoundException) { return Ayikla(Gomulu(), Dil.Sec("Gömülü liste", "Built-in list")) with { GomuluListe = true }; }
    }

    public static string[] Varsayilan => Ayikla(Gomulu(), Dil.Sec("Gömülü liste", "Built-in list")).Adlar;

    public static Liste Ayikla(string metin, string kaynak)
    {
        var adlar = new HashSet<string>(StringComparer.Ordinal);
        int no = 0, tekrar = 0;
        foreach (string satir in metin.Split('\n'))
        {
            no++;
            string s = satir.Trim().ToLowerInvariant();
            if (s.Length == 0 || s.StartsWith('#')) continue;
            string ad = Regex.Replace(s, @"^(https?://)?(www\.|\*\.)?|[/:?#\s].*$", "").Trim('.');
            if (s == "*") ad = "*";
            else if (ad.Length > 253 || !ad.Contains('.') || ad.Split('.').Any(x => x.Length is 0 or > 63
                || x[0] == '-' || x[^1] == '-' || x.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-')))
                || System.Net.IPAddress.TryParse(ad, out _))
                throw new IOException(string.Format(Dil.Sec("{0} içinde {1}. satır geçersiz. Alan adını kontrol et.", "Invalid domain on line {1} in {0}. Check the domain name."), kaynak, no));
            if (!adlar.Add(ad)) tekrar++;
        }
        if (adlar.Count == 0) throw new IOException(string.Format(Dil.Sec("{0} boş. En az bir alan adı ekle.", "{0} is empty. Add at least one domain."), kaynak));
        return new([.. adlar], kaynak, tekrar);
    }

    public sealed class Taslak
    {
        readonly string yol;
        public string Yol => yol;
        readonly string? ilk;
        public string Metin => (ilk ?? Gomulu()).ReplaceLineEndings();
        public bool Ozel => ilk != null;

        public Taslak() : this(Dosya) { }
        internal Taslak(string dosya)
        {
            yol = dosya;
            ilk = OkuMetin();
        }
        string? OkuMetin()
        {
            try { return File.ReadAllText(yol, new System.Text.UTF8Encoding(false,true)); }
            catch (FileNotFoundException) { return null; }
        }
        public void Kaydet(string yeni, bool tumuneIzin)
        {
            var sonuc = Ayikla(yeni, Dil.Sec("Site listesi", "Site list"));
            if (sonuc.Adlar.Contains("*") && !tumuneIzin)
                throw new IOException(Dil.Sec("Tüm uygun alan adları için onay gerekiyor.", "Confirm routing for all eligible domains first."));
            string gecici = yol + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool olustu = false;
            try
            {
                using (var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    olustu = true;
                    dosya.Write(System.Text.Encoding.UTF8.GetBytes(yeni.ReplaceLineEndings()));
                    dosya.Flush(true);
                }
                if (ilk != OkuMetin())
                    throw new IOException(Dil.Sec("Liste dışarıda değişti. Taslağını kopyalayıp pencereyi yeniden aç.", "The list changed outside Lite. Copy your draft and reopen the editor."));
                File.Move(gecici, yol, overwrite: ilk != null);
                olustu = false;
            }
            finally
            {
                // Silinemeyen geçici dosya asıl hatanın yerine geçmesin.
                if (olustu) try { File.Delete(gecici); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
    }
}
