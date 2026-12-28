// Kurulum ve kaldırmanın dosya ve süreç işleri. Yarıda kalan bir işlem çalışan sürümü bozmasın, sonuç doğru bildirilsin.

using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

static class GuvenliDosya
{
    public static string Yedek(string hedef) => hedef + ".eski";

    // Önce yanına yaz, diske indir, okuyup doğrula; sonra eskisini yedeğe kopyala ve yenisini TEK ADIMDA yerine koy
    // (aynı klasörde yeniden adlandırma). Hedef hiçbir an eksik kalmaz. Herhangi bir adımda hata olursa hedef eski hâlinde kalır.
    public static void Degistir(string hedef, byte[] baytlar) =>
        Degistir(hedef, baytlar, File.Exists(hedef) ? SHA256.HashData(File.ReadAllBytes(hedef)) : null);

    // beklenen: hedefin en başta görülen özeti (null: yoktu). Yedek de hedef de ona göre denetlenir: arada başka bir programın
    // koyduğu dosya eski sürüm sanılmaz, üzerine yazılmaz.
    public static void Degistir(string hedef, byte[] baytlar, byte[]? beklenen)
    {
        string gecici = hedef + ".yeni";
        bool yedeklendi = false, yerinde = false;
        try
        {
            using (var d = new FileStream(gecici, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                d.Write(baytlar);
                d.Flush(flushToDisk: true);
            }
            if (!SHA256.HashData(File.ReadAllBytes(gecici)).AsSpan().SequenceEqual(SHA256.HashData(baytlar)))
                throw new IOException(Dil.Sec("Yeni sürüm diske doğru yazılamadı.", "Could not write the new version to disk correctly."));
            if (beklenen != null)
            {
                bool Ayni(string yol) => SHA256.HashData(File.ReadAllBytes(yol)).AsSpan().SequenceEqual(beklenen);
                yedeklendi = true;
                Tekrarla(() => File.Copy(hedef, Yedek(hedef), overwrite: true));
                if (!Ayni(Yedek(hedef))) throw new IOException(Dil.Sec("Önceki sürümün yedeği doğrulanamadı.", "Could not verify the backup of the previous version."));
                Tekrarla(() =>
                {
                    if (!Ayni(hedef)) throw new IOException(Dil.Sec("Kurulum sırasında program dosyası değişti.", "The executable changed during installation."));
                    File.Move(gecici, hedef, overwrite: true);
                });
            }
            else Tekrarla(() => File.Move(gecici, hedef));
            yerinde = true;
        }
        finally
        {
            Sil(gecici);
            if (yedeklendi && !yerinde) Sil(Yedek(hedef)); // hedefe dokunulmadı, kopyası gereksiz
        }
    }

    // Yeni yazılmış bir dosyayı virüs tarayıcısı ya da dizinleyici kısa süre açık tutabilir: yerine koyma o an "erişim
    // engellendi" verebiliyor. Kısa aralıklarla en fazla ~2 sn yeniden dene; yine olmazsa hatayı ilet (hedef eski hâlinde kalır).
    public static void Tekrarla(Action is_)
    {
        for (int i = 0; ; i++)
            try { is_(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 10) { Thread.Sleep(200); }
    }

    // Yeni sürüm açılamadıysa eskisini geri koy. Yedek yoksa false.
    public static bool GeriDon(string hedef)
    {
        if (!File.Exists(Yedek(hedef))) return false;
        File.Move(Yedek(hedef), hedef, overwrite: true);
        return true;
    }

    public static void Sil(string yol)
    {
        try { File.Delete(yol); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // --- Hazır sinyali: kurulum, açtığı yeni sürümün gerçekten çalışır hâle geldiğini bununla anlar.
    // Her deneme için yeni bir ad: sabit ad, açık tutan başka bir süreç varken eski sinyali hemen verir.
    public const int BaslatilamadiKodu = 2; // uygulama açılamadı ve nedenini kullanıcıya kendisi söyledi (ör. port kullanımda)
    public const int ZatenAcikKodu = 3; // başka bir Altıgeçit Lite zaten açık
    public const string HazirOnEk = @"Local\AltigecitLite-hazir-";

    public static (EventWaitHandle Olay, string Ad) HazirOlayi()
    {
        while (true)
        {
            string ad = HazirOnEk + Guid.NewGuid().ToString("N");
            var olay = new EventWaitHandle(false, EventResetMode.ManualReset, ad, out bool yeni);
            if (yeni) return (olay, ad);
            olay.Dispose();
        }
    }

    public static bool HazirAdiGecerli(string ad) =>
        ad.StartsWith(HazirOnEk, StringComparison.Ordinal) && ad.Length == HazirOnEk.Length + 32 && ad[HazirOnEk.Length..].All(Uri.IsHexDigit);

    // Baslatilamadi: yeni sürüm açılamadığını ve nedenini kendisi söyledi (ör. port dolu). ZatenAcik: başka bir Altıgeçit Lite açık.
    // Coktu: sinyal vermeden kapandı. Gecikti: süre doldu ama süreç hâlâ çalışıyor (ikinci bir kopya açılmamalı).
    public enum HazirSonucu { Hazir, Baslatilamadi, ZatenAcik, Coktu, Gecikti, OnayBekliyor }

    // Yeni süreç hazır sinyalini verene, kapanana ya da süre dolana kadar bekler.
    public static HazirSonucu HazirBekle(Process surec, EventWaitHandle olay, TimeSpan sure,
        Semaphore soru, Semaphore yanit, TimeSpan? onaySuresi = null)
    {
        using var bitis = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(surec.Handle, ownsHandle: false) };
        // PAC sorusunu ya da bir hatayı okurken açılış süresini tüketme. Her aşamada süreç sonunu
        // izle. Kullanıcı yanıtladıktan sonra normal gecikme sınırı tekrar geçerli, ikinci bir pencere de çıkabilir.
        int i;
        while ((i = WaitHandle.WaitAny([olay, bitis, soru], sure)) == 2)
        {
            // Süre dolarsa yalnızca kurucu beklemeyi bırakır. Uygulama kararı
            // kullanıcıya bırakır, açık bir sürecin dosyaları geri alınmaz.
            i = WaitHandle.WaitAny([olay, bitis, yanit], onaySuresi ?? TimeSpan.FromMinutes(5));
            if (i == WaitHandle.WaitTimeout) return HazirSonucu.OnayBekliyor;
            if (i != 2) break;
        }
        if (i == 0 || olay.WaitOne(0)) return HazirSonucu.Hazir;
        if (i == WaitHandle.WaitTimeout) return HazirSonucu.Gecikti;
        surec.WaitForExit();
        return surec.ExitCode switch { BaslatilamadiKodu => HazirSonucu.Baslatilamadi, ZatenAcikKodu => HazirSonucu.ZatenAcik, _ => HazirSonucu.Coktu };
    }

    // --- Kilitler: kurulum, kaldırma ve uygulama aynı anda birbirinin dosyasına ve kaydına dokunmasın.
    // Adlı kilidi beklemeden almayı dener; başkası tutuyorsa null. Tutan süreç bırakmadan kapandıysa (terk edilmiş) alınmış sayılır.
    // Yönetici olarak açılmış bir kopyanın kilidine erişim reddedilir: o da tutuluyor demektir.
    public sealed class Kilit : IDisposable
    {
        readonly Mutex m;
        Kilit(Mutex m) => this.m = m;

        public static Kilit? Al(string ad)
        {
            Mutex m;
            try { m = new Mutex(false, ad); } catch (UnauthorizedAccessException) { return null; }
            try
            {
                if (m.WaitOne(0)) return new(m);
            }
            catch (AbandonedMutexException) { return new(m); }
            m.Dispose();
            return null;
        }

        public static bool Var(string ad)
        {
            try { if (!Mutex.TryOpenExisting(ad, out var m)) return false; m.Dispose(); return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        public void Dispose()
        {
            try { m.ReleaseMutex(); } catch (ApplicationException) { } // bu iş parçacığı tutmuyorsa
            m.Dispose();
        }
    }

    // --- Kaldırma: yalnızca Altıgeçit Lite'ın bilinen dosyaları silinir, klasördeki başka dosyalara dokunulmaz.
    // EXE en sona kalır: yan dosyalardan biri silinemezse EXE de silinmez. Windows'un kaldırma komutu bu EXE'yi çalıştırır;
    // EXE dururken kullanıcı Ayarlar > Uygulamalar'dan tekrar deneyebilir.
    public const string ExeAdi = "AltigecitLite.exe";
    public static readonly string[] YanDosyalar = ["siteler-lite.txt", ExeAdi + ".eski", ExeAdi + ".yeni"];
    public static string[] UygulamaDosyalari => [.. YanDosyalar, ExeAdi];

    // Silinemeyen: kullanımda olduğu için silinemeyen bilinen dosyalar. Korunan: tanınmayan dosya ve klasörler (başarısızlık değil).
    // ExeYok: işlem sonunda EXE yok (silindi ya da hiç yoktu). ExeDegisti: beklerken EXE başkasının olmuş, silinmedi.
    public sealed record SilmeSonucu(List<string> Silinemeyen, List<string> Korunan, bool ExeYok, bool ExeDegisti = false);

    // Bilinen dosyaları siler; kullanımdaysa süre dolana kadar yeniden dener. Klasör boş kalırsa onu da siler.
    // bizim: EXE hâlâ kaldırılmak istenen mi? Her denemede, silmeden hemen önce yeniden sorulur.
    public static SilmeSonucu UygulamaDosyalariniSil(string klasor, TimeSpan sure, Func<bool>? bizim = null)
    {
        if (!Directory.Exists(klasor)) return new([], [], true);
        string exe = Path.Combine(klasor, ExeAdi);
        var bitis = DateTime.UtcNow + sure;
        List<string> kalan;
        while (true)
        {
            kalan = [];
            foreach (string ad in YanDosyalar)
            {
                string yol = Path.Combine(klasor, ad);
                if (!File.Exists(yol)) continue;
                try { File.Delete(yol); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { kalan.Add(yol); }
            }
            if (kalan.Count == 0 && File.Exists(exe))
                try
                {
                    if (bizim?.Invoke() == false) return new([], [], false, ExeDegisti: true);
                    File.Delete(exe);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { kalan.Add(exe); }
            if (kalan.Count == 0 || DateTime.UtcNow >= bitis) break;
            Thread.Sleep(250);
        }
        List<string> korunan;
        try
        {
            korunan = Directory.GetFileSystemEntries(klasor).Where(y => !kalan.Contains(y, StringComparer.OrdinalIgnoreCase)
                && !(ExeAdi.Equals(Path.GetFileName(y), StringComparison.OrdinalIgnoreCase) && File.Exists(exe))).ToList(); // yan dosya silinemediği için bekletilen EXE korunan değil
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { korunan = []; } // klasör bu arada silinmiş ya da okunamıyor
        if (kalan.Count == 0 && korunan.Count == 0)
            try { Directory.Delete(klasor); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new(kalan, korunan, !File.Exists(exe));
    }

    // Kaldırma yardımcısının kendi geçici kopyasını, kendisi kapandıktan sonra siler. Yalnızca adı verilen dosyalar silinir; klasör
    // ancak boş kaldıysa kaldırılır (-Recurse yok). Ping ile zamanlama yok: PowerShell süreci PID'iyle bekler. Silinemeyen geçici
    // klasörde kalır (Windows zamanla temizler).
    public static ProcessStartInfo KendiniSilme(int pid, string geciciKlasor, IEnumerable<string> dosyalar)
    {
        // PowerShell ‘ ’ ‚ ‛ karakterlerini de tek tırnak sayar: kullanıcı adında (dolayısıyla geçici klasörde) geçebilirler.
        static string T(string s) => "'" + System.Text.RegularExpressions.Regex.Replace(s, "['\u2018-\u201B]", "$0$0") + "'";
        string klasor = T(geciciKlasor);
        string liste = string.Join(",", dosyalar.Select(d => T(Path.GetFileName(d))));
        return new(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command",
             $"Wait-Process -Id {pid} -Timeout 30 -ErrorAction SilentlyContinue; " +
             $"foreach ($d in @({liste})) {{ Remove-Item -LiteralPath (Join-Path {klasor} $d) -Force -ErrorAction SilentlyContinue }}; " +
             $"if (-not (Get-ChildItem -LiteralPath {klasor} -Force -ErrorAction SilentlyContinue)) {{ Remove-Item -LiteralPath {klasor} -Force -ErrorAction SilentlyContinue }}"])
        { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory };
    }
}
