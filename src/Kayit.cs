// Kullanıcıya özel ayarlar (%LOCALAPPDATA%\AltigecitLite) ve proxy kurtarma kaydı.
// Gezilen siteler buraya yazılmaz.

static class Kayit
{
    // Testler geçici bir klasör verir.
    public static string Klasor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AltigecitLite");
    public static string Yol(string ad) => Path.Combine(Klasor, ad);

    // Tam iki ASCII baytı. Tercih bir dosya adı, kaynak adı ya da kültür kodu olarak çalıştırılmaz.
    public static string? DilOku()
    {
        try
        {
            string yol = Yol("dil.txt");
            if ((File.GetAttributes(Klasor) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(yol) & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0) return null;
            using var dosya = File.OpenRead(yol);
            if (dosya.Length != 2) return null;
            Span<byte> kod = stackalloc byte[2];
            dosya.ReadExactly(kod);
            return kod.SequenceEqual("en"u8) ? "en" : kod.SequenceEqual("tr"u8) ? "tr" : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return null; }
    }

    public static bool DilYaz(bool ingilizce)
    {
        string yol = Yol("dil.txt");
        string gecici = yol + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool bizim = false;
        try
        {
            if ((Directory.CreateDirectory(Klasor).Attributes & FileAttributes.ReparsePoint) != 0) return false;
            if (File.Exists(yol) && (File.GetAttributes(yol) & FileAttributes.ReparsePoint) != 0) return false;
            // Var olan geçici dosyaya yazma. Başarısızlıkta yalnız kendi açtığımız dosyayı kaldır.
            using (var d = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                bizim = true;
                d.Write(ingilizce ? "en"u8 : "tr"u8);
                d.Flush(true);
            }
            File.Move(gecici, yol, overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (bizim)
            {
                try { File.Delete(gecici); }
                catch (Exception hata) when (hata is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
            return false;
        }
    }

    public static string? Oku(string ad)
    {
        try { return OkuKesin(ad); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Altıgeçit Lite'ın bu klasöre yazdığı dosyalar ve yazarken kullandığı geçici kopyaları (Yaz: ad + ".tmp").
    public static readonly string[] Dosyalar = ["eski-proxy.txt", "otomatik-yakalama-kapali.txt", "tema.txt", "dil.txt"];

    // Kaldırırken: yalnızca bu tam adları siler. Saklanan bozuk proxy yedeklerine, başka .tmp dosyalarına ve tanımadığı dosya ya da
    // klasörlere dokunmaz. Klasör boş kalırsa onu da siler. Kalanların yollarını döndürür.
    public static List<string> KaldirmadaTemizle()
    {
        if (!Directory.Exists(Klasor)) return [];
        foreach (string ad in Dosyalar.SelectMany(d => d == "dil.txt" ? new[] { d } : new[] { d, d + ".tmp" }))
            if (File.Exists(Yol(ad))) File.Delete(Yol(ad));
        var kalan = Directory.GetFileSystemEntries(Klasor).ToList();
        if (kalan.Count == 0) Directory.Delete(Klasor);
        return kalan;
    }

    // Dosya yoksa null, var ama okunamıyorsa hata: "yok" ile "okunamadı" karışmasın.
    public static string? OkuKesin(string ad)
    {
        try { return File.ReadAllText(Yol(ad)); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    // null: dosyayı sil. false: yazılamadı.
    public static bool Yaz(string ad, string? metin)
    {
        try
        {
            if (metin == null) { if (Directory.Exists(Klasor)) File.Delete(Yol(ad)); return true; }
            Directory.CreateDirectory(Klasor);
            // Önce yanına yaz ve diske indir, sonra tek adımda yerine koy: elektrik kesilse de yarım dosya kalmasın.
            using (var d = File.Create(Yol(ad) + ".tmp"))
            {
                d.Write(System.Text.Encoding.UTF8.GetBytes(metin));
                d.Flush(flushToDisk: true);
            }
            File.Move(Yol(ad) + ".tmp", Yol(ad), overwrite: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
