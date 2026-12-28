// Dağıtım EXE'sini tek tıkla kurar ve normal bir program gibi kaldırır. Bu dosya yalnızca pencereleri gösterir;
// dosya, kayıt ve geri dönüş işleri KurulumIslemi.cs'te (testli).
// Kurulum yeri: %LOCALAPPDATA%\Programs\AltigecitLite (yönetici izni gerekmez). Masaüstü ve Başlat menüsüne kısayol,
// Ayarlar > Uygulamalar'a kaldırma kaydı eklenir. Projenin Uygulama klasöründeki geliştirme kopyası hiç sormaz.

using System.Diagnostics;

static class Kurulum
{
    static string Klasor => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AltigecitLite");
    static string Bu => Environment.ProcessPath!;

    static KurulumOrtami Ortam() => new()
    {
        Klasor = Klasor,
        Kisayollar =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Altıgeçit Lite.lnk"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Altıgeçit Lite.lnk"),
        ],
        KisayolYap = KisayolYap,
        KisayolHedefi = KisayolHedefi,
    };

    public static string KuruluExe => Path.Combine(Klasor, GuvenliDosya.ExeAdi);
    public static bool Kurulu => string.Equals(Bu, KuruluExe, StringComparison.OrdinalIgnoreCase);
    static bool Gelistirme => File.Exists(Path.Combine(Path.GetDirectoryName(Bu)!, "..", "src", "AltigecitLite.csproj"));

    // Lite'tan önceki ayrı uygulama. Yalnızca kuruluysa kurulum penceresinde ondan söz edilir.
    static bool KlasikKurulu => File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Altigecit", "Altigecit.exe"));

    static bool BaslangicAcik(string exe)
    {
        try { return Baslangic.AcikMi(exe); }
        catch (Exception e) when (KurulumIslemi.Beklenen(e)) { return false; }
    }

    static Process? Baslat(string exe, string[] args)
    {
        var bilgi = new ProcessStartInfo(exe, args) { WorkingDirectory = Path.GetDirectoryName(exe)! };
        // Kaldırma yardımcısı başladığında tercih dosyası zaten temizlenmiştir.
        if (args is ["--kaldir-son", ..]) bilgi.Environment["ALTIGECITLITE_HELPER_LANG"] = Dil.Sec("tr", "en");
        return Process.Start(bilgi);
    }

    static void Mesaj(string metin, MessageBoxIcon simge = MessageBoxIcon.Information) =>
        MessageBox.Show(metin, "Altıgeçit Lite", MessageBoxButtons.OK, simge);

    static string TekrarYolu => Dil.Sec("Altıgeçit Lite Ayarlar > Uygulamalar listesinde duruyor, oradan tekrar kaldırabilirsin.", "Altıgeçit Lite is still listed under Settings > Apps. You can retry uninstalling it there.");

    public static (TaskDialogPage Sayfa, TaskDialogButton Kur, TaskDialogButton Gec) Soru(bool guncelleme, bool baslasin)
    {
        var kur = new TaskDialogButton(guncelleme ? Dil.Sec("Güncelle", "Update") : Dil.Sec("Kur", "Install"));
        var gec = new TaskDialogButton(Dil.Sec("Kurmadan çalıştır", "Run without installing"));
        var baslat = new TaskDialogVerificationCheckBox(Dil.Sec("Bilgisayar açılınca kendiliğinden başlasın", "Start automatically when I sign in"), baslasin);
        var sayfa = new TaskDialogPage
        {
            Caption = "Altıgeçit Lite", Icon = TaskDialogIcon.Information,
            Heading = guncelleme ? Dil.Sec("Altıgeçit Lite'ı bu sürümle güncelleyeyim mi?", "Update Altıgeçit Lite to this version?") : Dil.Sec("Altıgeçit Lite'ı bilgisayarına kurayım mı?", "Install Altıgeçit Lite on this PC?"),
            Text = (KlasikKurulu ? Dil.Sec("Lite ayrı kurulur. Klasik Altıgeçit açıksa önce onu kapat. Windows ile başlatmayı tek sürümde etkinleştir.\n", "Lite installs separately. Close classic Altıgeçit from the system tray first. Enable Windows startup for only one version.\n")
                       : guncelleme ? Dil.Sec("Site listen ve ayarların korunur.\n", "Your site list and settings are kept.\n")
                       : Dil.Sec("Masaüstüne ve Başlat menüsüne kısayol eklenir.\n", "Shortcuts are added to the desktop and Start menu.\n")) +
                   Dil.Sec("Yönetici izni gerekmez. Kaldırmak için: Ayarlar > Uygulamalar > Altıgeçit Lite.", "No administrator rights required. To uninstall, open Settings > Apps > Altıgeçit Lite."),
            Buttons = { kur, gec }, DefaultButton = kur, Verification = baslat,
            AllowCancel = true, // X ve Esc: hiçbir şey yapmadan çık
        };
        return (sayfa, kur, gec);
    }

    // true: kurulum denendi (başarılı ya da değil) ya da vazgeçildi, bu süreç kapanmalı.
    public static bool GerekirseKur()
    {
        if (Kurulu || Gelistirme) return false;
        var o = Ortam();
        // Aynı anda iki kurulum ya da kurulumla kaldırma birbirinin dosyasını ve sinyalini karıştırmasın.
        using var kurulumKilidi = GuvenliDosya.Kilit.Al(o.KurulumKilidi);
        if (kurulumKilidi == null)
        {
            Mesaj(Dil.Sec("Başka bir Altıgeçit Lite kurulumu ya da kaldırması sürüyor. O bitince bu dosyayı gerekirse tekrar aç.", "Another installation or removal of Lite is in progress. Wait until it finishes before opening this file again."));
            return true;
        }

        bool guncelleme = File.Exists(o.Exe);
        // Güncellemede şimdiki ayar korunsun: ilk kurulumda işareti kaldıran biri fark etmeden yeniden açmasın.
        var (sayfa, kur, gec) = Soru(guncelleme, guncelleme ? BaslangicAcik(o.Exe) : !Baslangic.KlasikKaydiVar());
        var secim = TaskDialog.ShowDialog(sayfa);
        if (secim == gec) return false;
        if (secim != kur) return true;

        bool otomatik = sayfa.Verification!.Checked;
        if (otomatik && Baslangic.KlasikKaydiVar() && !BaslangicAcik(o.Exe))
        {
            Mesaj(Dil.Sec("Klasik Altıgeçit için bir Windows başlangıç kaydı var. Lite otomatik başlatılmadan kurulacak. Daha sonra klasik sürümde otomatik başlatmayı kapatıp Lite penceresinden açabilirsin.", "Classic Altıgeçit already starts with Windows. Lite will be installed with automatic startup off. To switch, disable startup in the classic version first, then enable it in Lite."));
            otomatik = false;
        }

        static bool ListeDegissin(byte[] icerik)
        {
            using var okuyucu = new StreamReader(new MemoryStream(icerik));
            Siteler.Liste liste;
            try { liste = Siteler.Ayikla(okuyucu.ReadToEnd(), "siteler-lite.txt"); }
            catch (IOException e) { Mesaj(e.Message + Dil.Sec(" Yan dosya içe aktarılmadı.", " The file next to the app was not imported.")); return false; }
            string kapsam = liste.Adlar.Contains("*") ? Dil.Sec("\nDikkat! Yıldız tüm uygun alan adlarını kapsar.", "\nWarning! The wildcard includes every eligible domain.") : "";
            return MessageBox.Show(string.Format(Dil.Sec("EXE yanındaki liste paket içeriğine dahil değildir. {0}{1}\n", "The list next to the EXE is not part of the package. {0}{1}\n"), liste.Bilgi, kapsam) +
                Dil.Sec("Bu listeyi içe aktarıp varsa kurulu listeyi değiştirmek istiyor musun? Emin değilsen Hayır'ı seç.", "Import this list and replace any installed list? If unsure, select No."),
                "Altıgeçit Lite", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
        KurulumIslemi.KurulumSonucu sonuc;
        try
        {
            sonuc = KurulumIslemi.Kur(o, File.ReadAllBytes(Bu), Application.ProductVersion, otomatik,
                Path.Combine(Path.GetDirectoryName(Bu)!, "siteler-lite.txt"), ListeDegissin);
        }
        catch (Exception e) when (KurulumIslemi.Beklenen(e))
        {
            Mesaj(string.Format(Dil.Sec("Kurulum tamamlanamadı. {0}", "Could not complete installation. {0}"), e.Message), MessageBoxIcon.Error);
            return true;
        }
        string ne = guncelleme ? Dil.Sec("güncellenemedi", "update failed") : Dil.Sec("kurulamadı", "installation failed");
        switch (sonuc.Durum)
        {
            case KurulumIslemi.KurulumDurumu.UygulamaAcik:
                Mesaj(Dil.Sec("Altıgeçit veya Lite açık. Kurulum için açık sürümü tepsi simgesinden kapatıp bu dosyayı yeniden aç.", "Altıgeçit or Lite is running. Close it from the system tray, then open this file again."));
                return true;
            case KurulumIslemi.KurulumDurumu.GeriDonuldu:
                if (sonuc.Onceki == null) { Mesaj(sonuc.Hata + Dil.Sec(" Değişiklik yapılmadı.", " No changes were made."), MessageBoxIcon.Error); return true; }
                Mesaj(string.Format(Dil.Sec("Altıgeçit Lite {0}: {1}\n\nYapılan değişiklikler geri alındı", "Altıgeçit Lite {0}: {1}\n\nChanges were rolled back"), ne, sonuc.Hata) +
                      (guncelleme ? Dil.Sec("; önceki sürüm ve ayarları yerinde.", ". The previous version and settings are intact.") : "."), MessageBoxIcon.Error);
                return true;
            case KurulumIslemi.KurulumDurumu.GeriDonulemedi:
                Mesaj(string.Format(Dil.Sec("Altıgeçit Lite {0}: {1}\n\nŞunlar eski hâline getirilemedi:\n", "Altıgeçit Lite {0}: {1}\n\nThe following could not be restored:\n"), ne, sonuc.Hata) + string.Join("\n", sonuc.Donulemeyen) +
                      string.Format(Dil.Sec("\n\nKlasör: {0}", "\n\nFolder: {0}"), o.Klasor), MessageBoxIcon.Error);
                return true;
        }

        var acilis = KurulumIslemi.Ac(o, sonuc.Onceki!, Baslat, TimeSpan.FromSeconds(15));
        string kod = acilis.CikisKodu is int k ? string.Format(Dil.Sec(" (çıkış kodu {0})", " (exit code {0})"), k) : "";
        switch (acilis.Durum)
        {
            case KurulumIslemi.AcilisDurumu.Hazir:
            case KurulumIslemi.AcilisDurumu.Baslatilamadi: // nedenini yeni sürüm kendisi söyledi (ör. port kullanımda)
                break;
            case KurulumIslemi.AcilisDurumu.ZatenAcik:
                Mesaj(Dil.Sec("Altıgeçit Lite kuruldu ama başka bir Altıgeçit ya da Lite açık olduğu için yenisi açılmadı. Açık olanı kapatıp yenisini kısayolundan aç.", "Lite was installed but another Altıgeçit or Lite is running. Close it and start the new version from the shortcut."));
                break;
            case KurulumIslemi.AcilisDurumu.OnayBekliyor:
                // Kullanıcının önünde soru var. İkinci bir pencere açma.
                break;
            case KurulumIslemi.AcilisDurumu.Gecikti:
                Mesaj(Dil.Sec("Altıgeçit Lite kuruldu ama 15 saniye içinde açılmadı. Biraz bekle; saatin yanında yeşil simgesi çıkmazsa bu dosyayı tekrar aç.", "Lite was installed but did not start within 15 seconds. Wait a moment. If the green tray icon does not appear, reopen this file."),
                    MessageBoxIcon.Warning);
                break;
            case KurulumIslemi.AcilisDurumu.GeriDonuldu:
                Mesaj(string.Format(Dil.Sec("Yeni sürüm açılamadı{0}. Önceki sürüme ve ayarlarına geri dönüldü", "The new version could not start{0}. Restored the previous version and settings"), kod) + acilis.Onceki switch
                {
                    KurulumIslemi.OncekiSurum.Acildi => Dil.Sec(", o açıldı.", ". The previous version started."),
                    KurulumIslemi.OncekiSurum.Baslatildi => Dil.Sec(" ve o başlatıldı, ama hazır olduğu doğrulanamadı. Saatin yanında yeşil simge çıkmazsa kısayolundan aç.", ". The previous version started but did not confirm it was ready. If the green tray icon does not appear, open Lite from its shortcut."),
                    _ => Dil.Sec(", ama o da açılamadı. Altıgeçit Lite'ı kısayolundan açmayı dene.", ". The previous version could not start either. Try opening Lite from its shortcut."),
                }, MessageBoxIcon.Error);
                break;
            case KurulumIslemi.AcilisDurumu.Kaldirildi:
                Mesaj(string.Format(Dil.Sec("Altıgeçit Lite açılamadı{0}. Kurulum geri alındı; bilgisayarında bir şey değişmedi.", "Altıgeçit Lite could not start{0}. Installation was rolled back. Nothing changed on your PC."), kod), MessageBoxIcon.Error);
                break;
            default:
                Mesaj(string.Format(Dil.Sec("Altıgeçit Lite açılamadı{0} ve şunlar eski hâline getirilemedi:\n", "Altıgeçit Lite could not start{0}. The following could not be restored:\n"), kod) + string.Join("\n", acilis.Donulemeyen) +
                      string.Format(Dil.Sec("\n\nKlasör: {0}", "\n\nFolder: {0}"), o.Klasor), MessageBoxIcon.Error);
                break;
        }
        return true;
    }

    public static int Kaldir()
    {
        if (MessageBox.Show(Dil.Sec("Altıgeçit Lite kaldırılsın mı?\n\nKişisel site listen varsa silinir. Önce yedekle.\n", "Uninstall Altıgeçit Lite?\n\nAny custom site list will be deleted. Back it up first.\n") + Path.Combine(Klasor, "siteler-lite.txt") + "\n\n" +
            Dil.Sec("Kurtarma için saklanan proxy yedekleri varsa bunlar korunur ve konumları gösterilir.", "Any proxy recovery backups will be kept and their locations shown."),
            "Altıgeçit Lite", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return 1;
        KurulumIslemi.KaldirmaSonucu s;
        // Önce Windows'un proxy ayarı. Geri alınamazsa hiçbir şey silinmez: eski ayarın yedeği ve Altıgeçit Lite yerinde kalır.
        byte[] kendi;
        try { kendi = File.ReadAllBytes(Bu); }
        catch (Exception e) when (KurulumIslemi.Beklenen(e))
        {
            Mesaj(string.Format(Dil.Sec("Altıgeçit Lite kaldırılmadı: kendi dosyası okunamadı.\n\n{0}\n\nBiraz sonra tekrar dene.", "Lite was not removed. Could not read its executable.\n\n{0}\n\nTry again shortly."), e.Message), MessageBoxIcon.Error);
            return 1;
        }
        try { s = KurulumIslemi.Kaldir(Ortam(), kendi, SistemProxy.ArtigiTemizle, Baslat); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException
                                    or System.ComponentModel.Win32Exception)
        {
            Mesaj(string.Format(Dil.Sec("Altıgeçit Lite kaldırılmadı: Windows'un proxy ayarı eski hâline getirilemedi.\n\n{0}\n\n", "Lite was not removed. Could not restore the Windows proxy settings.\n\n{0}\n\n"), e.Message) +
                  Dil.Sec("Eski ayarın yedeği korunuyor. Bilgisayarı yeniden başlatıp tekrar dene.", "The backup was kept. Restart your PC and try again."), MessageBoxIcon.Error);
            return 1;
        }
        switch (s.Durum)
        {
            case KurulumIslemi.KaldirmaDurumu.KurulumSuruyor:
                Mesaj(Dil.Sec("Bir Altıgeçit Lite kurulumu ya da kaldırması sürüyor. O bitince tekrar dene.", "Lite installation or removal is in progress. Try again when it finishes."));
                return 1;
            case KurulumIslemi.KaldirmaDurumu.UygulamaAcik:
                Mesaj(Dil.Sec("Altıgeçit veya Lite açık. Kaldırmak için açık sürümü tepsi simgesinden kapatıp tekrar dene.", "Altıgeçit or Lite is running. Close it from the system tray and try again."));
                return 1;
            case KurulumIslemi.KaldirmaDurumu.YardimciBaslamadi:
                Mesaj(Dil.Sec("Altıgeçit Lite tam kaldırılamadı.\n\n", "Altıgeçit Lite could not be fully removed.\n\n") + string.Join("\n", s.Notlar), MessageBoxIcon.Warning);
                return 1;
        }
        return 0; // sonucu yardımcı söyler
    }

    // Kaldırma yardımcısı (geçici klasördeki kopya, --kaldir-son). Yerini doğrular, asıl kaldırıcının kapanmasını bekler, kilitleri
    // alır ve program dosyalarını siler. Bunlardan biri olmazsa hiçbir program dosyası silinmez ve nedeni söylenir.
    public static int KaldirSon(string[] args)
    {
        var o = Ortam();
        if (KurulumIslemi.Ayristir(args) is not { } b || !KurulumIslemi.YerGecerli(o, Bu, b))
        {
            Mesaj(Dil.Sec("Kaldırma yardımcısı beklenmeyen bir yerden ya da eksik bilgiyle çalıştırıldı. Hiçbir şey silinmedi.", "The uninstall helper started from an unexpected location or with missing information. No files were deleted."), MessageBoxIcon.Warning);
            return 1;
        }
        string bura = Path.GetDirectoryName(Bu)!;
        string notDosyasi = Path.Combine(bura, KurulumIslemi.NotDosyasi);
        List<string> notlar = [];
        try { notlar = [.. File.ReadAllLines(notDosyasi)]; }
        catch (Exception e) when (KurulumIslemi.Beklenen(e))
        {
            notlar.Add(string.Format(Dil.Sec("Kaldırma notları okunamadı. Kalan proxy yedeklerini paylaşma. Ayar klasörünü kontrol et.\n{0}", "Could not read the uninstall notes. Do not share remaining proxy backups. Check the settings folder.\n{0}"), Kayit.Klasor));
        }
        string ekNot = notlar.Count > 0 ? "\n\n" + string.Join("\n", notlar) : "";
        try
        {
            if (!KurulumIslemi.AnaKapandi(b.Pid, b.Acilis, TimeSpan.FromSeconds(30)))
            {
                Mesaj(Dil.Sec("Kaldırma tamamlanamadı: kaldırma penceresi 30 saniyede kapanmadı. Program dosyaları silinmedi.\n\n", "The uninstall window did not close within 30 seconds. Program files were kept.\n\n") + TekrarYolu + ekNot, MessageBoxIcon.Warning);
                return 1;
            }
            using var kurulum = GuvenliDosya.Kilit.Al(o.KurulumKilidi);
            using var uygulama = kurulum == null ? null : GuvenliDosya.Kilit.Al(o.UygulamaKilidi);
            if (uygulama == null)
            {
                Mesaj(Dil.Sec("Kaldırma yarıda bırakıldı: bu arada Altıgeçit Lite yeniden açılmış ya da bir kurulum başlamış. Program dosyaları silinmedi.\n\n", "Lite reopened or another installation started. Removal stopped. Program files were kept.\n\n") + TekrarYolu + ekNot,
                    MessageBoxIcon.Warning);
                return 1;
            }
            while (true)
            {
                var s = KurulumIslemi.Sil(o, b.Ozet, TimeSpan.FromSeconds(10));
                var satirlar = new List<string>(notlar);
                if (s.Dosyalar?.Korunan.Count > 0)
                    satirlar.Add(string.Format(Dil.Sec("Program klasöründe Altıgeçit Lite'a ait olmayan dosyalar olduğu için klasör bırakıldı: {0}", "The program folder contains unrelated files and was kept: {0}"), o.Klasor));
                string ek = satirlar.Count > 0 ? "\n\n" + string.Join("\n", satirlar) : "";
                switch (s.Durum)
                {
                    case KurulumIslemi.SilmeDurumu.Tamam:
                        Mesaj(Dil.Sec("Altıgeçit Lite kaldırıldı.", "Altıgeçit Lite was removed.") + ek, satirlar.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                        return 0;
                    case KurulumIslemi.SilmeDurumu.ExeDegismis:
                        Mesaj(Dil.Sec("Kaldırma durduruldu: Altıgeçit Lite'ın program dosyası bu arada değişmiş (yeni bir kurulum yapılmış olabilir). ", "Uninstall stopped because the executable changed. Another installation may have started. ") +
                              Dil.Sec("Program dosyaları silinmedi.\n\n", "Program files were kept.\n\n") + TekrarYolu + ek, MessageBoxIcon.Warning);
                        return 1;
                    case KurulumIslemi.SilmeDurumu.KayitKaldi:
                        Mesaj(string.Format(Dil.Sec("Program dosyaları silindi ama Ayarlar > Uygulamalar listesindeki Altıgeçit Lite kaydı silinemedi ({0}). ", "Program files were removed, but the entry in Settings > Apps could not be removed ({0}). "), s.Hata) +
                              Dil.Sec("Oradaki satır artık çalışmaz.", "That entry will no longer work.") + ek, MessageBoxIcon.Warning);
                        return 1;
                }
                var tekrar = new TaskDialogButton(Dil.Sec("Tekrar dene", "Retry"));
                var sayfa = new TaskDialogPage
                {
                    Caption = "Altıgeçit Lite", Icon = TaskDialogIcon.Warning, Heading = Dil.Sec("Altıgeçit Lite'ın bazı dosyaları silinemedi", "Some Altıgeçit Lite files could not be removed"),
                    Text = string.Join("\n", s.Dosyalar!.Silinemeyen.Select(Path.GetFileName)) + string.Format(Dil.Sec("\n\nKlasör: {0}\n", "\n\nFolder: {0}\n"), o.Klasor) +
                           Dil.Sec("Kullanan bir program varsa kapatıp tekrar dene. Vazgeçersen ", "Close any app using these files and try again. If you cancel, ") + TekrarYolu + ek,
                    Buttons = { tekrar, TaskDialogButton.Close }, DefaultButton = tekrar, AllowCancel = true,
                };
                if (TaskDialog.ShowDialog(sayfa) != tekrar) return 1;
            }
        }
        finally
        {
            try { Process.Start(GuvenliDosya.KendiniSilme(Environment.ProcessId, bura, KurulumIslemi.YardimciDosyalari)); }
            catch (System.ComponentModel.Win32Exception) { } // silinemezse geçici klasörde kalır
        }
    }

    // Kapatılmış olabilir (sıkılaştırılmış Windows): o zaman kurulum geri alınabilsin diye beklenen türden bir hata.
    static object Kabuk() => Type.GetTypeFromProgID("WScript.Shell") is Type t && Activator.CreateInstance(t) is object k ? k
        : throw new IOException(Dil.Sec("Windows'un kısayol bileşeni (WScript.Shell) bu bilgisayarda kapalı.", "The Windows shortcut component (WScript.Shell) is disabled on this PC."));

    static void KisayolYap(string yol, string hedef)
    {
        dynamic kabuk = Kabuk();
        dynamic k = kabuk.CreateShortcut(yol);
        k.TargetPath = hedef;
        k.WorkingDirectory = Path.GetDirectoryName(hedef);
        k.IconLocation = hedef + ",0";
        k.Description = "Altıgeçit Lite";
        k.Save();
    }

    static string? KisayolHedefi(string yol)
    {
        dynamic kabuk = Kabuk();
        return (string?)kabuk.CreateShortcut(yol).TargetPath;
    }
}
