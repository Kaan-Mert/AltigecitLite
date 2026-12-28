# Altıgeçit Lite’a katkı

Bir hatayı bildirirken beklediğin ve gördüğün sonucu, en kısa tekrar adımlarını ve pencerenin başlığındaki sürümü yaz. Gerçek bağlantı kaydı yerine örnek veri kullan. Güvenlik açığını herkese açık kayda ekleme. [Özel bildirim yolunu izle](SECURITY.md).

## Yerel doğrulama

Windows x64, [global.json](global.json) dosyasındaki .NET SDK, PowerShell 7, Python 3.13 ve OpenSSL ile proje kökünde çalıştır.

```powershell
pwsh -NoProfile -File ./surum-uret.ps1 -SadeceTest
```

Aynı anda bir test turu çalıştır. Bazı testler sabit yerel portları paylaşır. Betik geçici bir kopya kullanır ve dağıtım dosyalarını değiştirmez.

| Grup | Nasıl sınanıyor? |
| --- | --- |
| Yerel ağ | Yerel TLS sunucuları, bağlantı kesintileri ve çift yönlü aktarım |
| Çekirdek | DNS, TLS ayrıştırma, proxy seçimi ve dosya işlemleri |
| Proxy ayarı | Sahte WinINET ile geri yükleme ve kesinti senaryoları |
| Discord | Geçici istemciler, UDP soketleri ve örnek günlükler |
| Kurulum | Geçici dizin, sahte kayıt defteri ve adım adım hata denemeleri |
| Arayüz | Ayrı Windows masaüstünde gerçek WinForms kontrolleri, bellekte test panosu ve geçici site listesi |

Arayüz testi Windows panosuna erişmez. Tanılama örnek verilerle sınanır. Test, ayrı masaüstü oluşturamazsa durur. Bu testler temiz bir Windows kullanıcı profilinde kurulumu veya sistem panosuna aktarımı doğrulamaz.

Projeler doğrudan ve geçişli NuGet paketlerini denetler. SDK güncellerken `global.json` dosyasını ayrı bir değişiklikte güncelle ve tüm paket üretimini yeniden doğrula.

Discord testleri önce çocuğun gerçek yetkisini Windows oturumuyla karşılaştırır. Normal, yükseltilmiş ve okunamayan yetki durumlarını ayrıca yalnızca geçici test istemcisi için canlandırır. Bu denemeler gerçek yönetici Discord oturumunun yerini tutmaz.

## Değişiklik gönderirken

- Hata düzeltmesinde önce hatayı gösteren küçük bir test ekle. `test/senaryolar.tsv` içinde grup adı ile sabit test başlığını tek sekmeyle ayır. Değişken veriyi başlığın sonrasına yaz.
- Yeni kaynak, belge ve görselleri `surum-uret.ps1` içindeki açık listeye ekle. Görsellerin ikili dosya olarak kopyalandığını doğrula.
- Kişisel ayarları, günlükleri ve derleme çıktılarını ekleme. Göndermeden önce `git diff --cached` ile son halini oku.
- Kullanıcıya etkisini, uyguladığın testleri ve denemediğin durumları yaz. Görsel bir değişiklikte kişisel veri içermeyen bir örnek ekle.
- Lite’ın kullanıcı izniyle çalışma modelini ve EXE boyut sınırını koru. Sürüm çıkarmak için [yayın kontrol listesini](docs/YAYIN.md) kullan.
