# Altıgeçit Lite

[![Testler](https://github.com/Kaan-Mert/AltigecitLite/actions/workflows/windows.yml/badge.svg?branch=main)](https://github.com/Kaan-Mert/AltigecitLite/actions/workflows/windows.yml)
[![Lisans MIT](https://img.shields.io/badge/lisans-MIT-105948)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4)

[English](README.en.md)

HTTPS bağlantısının ilk mesajında gidilen sitenin adı açık yazar. Bazı ağlar derin paket incelemesiyle (DPI) bu ada bakıp bağlantıyı keser. Altıgeçit Lite, seçtiğin siteler için bu ilk mesajı bölerek gönderen küçük bir Windows uygulamasıdır. Şifreyi çözmez; sertifika, sürücü ya da yönetici izni istemez.

<p align="center">
  <a href="https://github.com/Kaan-Mert/AltigecitLite/releases/latest"><img src="docs/indir.svg" width="340" alt="Altıgeçit Lite'ı indir. Windows 11, 64 bit, ZIP"></a>
</p>

<p align="center">
  <img src="docs/demo.webp" width="510" alt="Gündüzden geceye ve geceden gündüze geçen Altıgeçit Lite penceresi">
</p>

## İndir ve kur

Windows 11 (64 bit) için hazırlandı ve orada denendi.

1. Yukarıdaki **İndir** düğmesine bas. Açılan sayfanın altındaki **Assets** listesinde adı `win-x64.zip` ile biten dosyaya tıkla.
2. ZIP’e sağ tıkla, **Tümünü ayıkla**’yı seç. Çıkan klasörde `AltigecitLite.exe` dosyasını aç ve **Kur**’a bas.
3. Discord’u ya da tarayıcını her zamanki gibi aç.

**Hazır listede yalnızca Discord adresleri var.** Başka bir site için **Site listesini düzenle**’ye bas, sitenin adını ekle ve Lite’ı kapatıp aç.

| Bununla karşılaşırsan | Ne yapmalısın? |
| --- | --- |
| Windows “.NET” kurmanı istiyor | [.NET 10 Desktop Runtime x64](https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe) dosyasını Microsoft’tan indirip kur, sonra Lite’ı yeniden aç. |
| “Windows bilgisayarınızı korudu” uyarısı | Program dijital olarak imzalı değil. Yalnızca bu sayfadan indirdiysen **Ek bilgi → Yine de çalıştır**’a bas, emin değilsen açma. [Dosyayı doğrulama](SECURITY.md#paket-doğrulama) |
| Discord güncelleme ekranında kalıyor | Lite penceresindeki **Discord’u aç** düğmesine bas. |

Yeşil **Code** düğmesindeki “Download ZIP” programı değil, kaynak kodunu indirir. Bütün sürümler [Releases](https://github.com/Kaan-Mert/AltigecitLite/releases) sayfasında.

## Kullanım

- **Küçült:** Lite saatin yanında çalışmaya devam eder. **Çarpı:** Lite kapanır ve Windows’un önceki proxy ayarı geri gelir.
- **Site listesini düzenle:** Her satıra bir alan adı yaz (`ornek.com`), kaydet, Lite’ı kapatıp aç. Alt alan adları dahildir. Tek başına `*` bütün siteleri kapsar.
- **Discord’u otomatik yakala:** Yeni açılan Discord’u bir kez yeniden başlatır. Yalnızca tarayıcı kullanıyorsan kapatabilirsin.
- **Güneş ve hilal:** Gündüz ve gece görünümü arasında geçer. **English / Türkçe** düğmesi dili değiştirir.
- **Bir şey açılmazsa:** **Ayrıntılar → Hatalar** nedeni yazar. **Bağlantı yardımı** adım adım yol gösterir.

<details>
<summary>Güncelleme ve kaldırma</summary>

**Güncelleme:** Açık Lite’ı kapat. Yeni ZIP’i indirip ayıkla, `AltigecitLite.exe` dosyasını aç ve **Güncelle**’ye bas. Eskisinin üzerine kurulur; site listen ve ayarların korunur.

**Kaldırma:** Ayarlar → Uygulamalar → Yüklü uygulamalar → Altıgeçit Lite → Kaldır. Site listeni değiştirdiysen önce `siteler-lite.txt` dosyasını yedekle. Klasörü açmak için Dosya Gezgini’nin adres çubuğuna `%LOCALAPPDATA%\Programs\AltigecitLite` yaz.

</details>

## Nasıl çalışır?

```mermaid
flowchart LR
    A[Tarayıcı] --> P{Windows PAC}
    P -->|Listedeki siteler| L["Lite · 127.0.0.1"]
    P -->|Diğer siteler| D[Doğrudan bağlantı]
    C[Discord güncelleyicisi] -->|Sürece özel ayar| L
    L -->|İlk mesaj bölünür| S[Hedef sunucu]
```

- **TLS katmanında çalışır.** İlk mesaj TLS kaydı veya TCP paketi düzeyinde bölünür. Dört yöntem sırayla denenir, işe yarayan hatırlanır. Adresler şifreli DNS ile çözülür.
- **Ayarını geri verir.** Önceki proxy ayarı Windows DPAPI ile korunur. Zorla kapanmadan sonraki açılış yarım kalan ayarı onarır.
- **Kurulum geri dönebilir.** Yeni sürüm açılamazsa dosyalar, kısayollar ve kayıtlar önceki hâline döner.
- **Görüşmeyi korur.** Otomatik yakalama, sesli görüşme olasılığı gördüğünde Discord’a dokunmaz.
- **500’den fazla otomatik kontrol.** Yerel TLS sunucuları, sahte kayıt defteri, geçici süreçler ve ayrı bir Windows masaüstü kullanır.
- **Dış paket kullanmaz.** Tek EXE 1 MB’ın altında kalır ve sınır her derlemede denetlenir.

**Sınırları:** VPN değildir, IP adresini gizlemez. Discord’un sesi Lite’tan geçmez. Sonuç ağına bağlıdır. Yönetici olarak çalışan Discord ve yeni Phoenix istemcisiyle henüz denenmedi. Ayrıntılar [teknik belgede](docs/TEKNIK.md).

## Geliştirme

Windows x64, [global.json](global.json) içindeki .NET SDK, PowerShell 7, Python 3.13 ve OpenSSL gerekir.

```powershell
pwsh -NoProfile -File ./surum-uret.ps1 -SadeceTest
```

[Katkı ve testler](CONTRIBUTING.md) · [Teknik belge](docs/TEKNIK.md) · [Güvenlik ve gizlilik](SECURITY.md) · [Sürüm notları](CHANGELOG.md)

## Sorumluluk reddi

Altıgeçit Lite ağ araştırması, gizlilik ve eğitim amacıyla geliştirilmiş, ücretsiz ve açık kaynaklı bir yazılımdır. [MIT lisansı](LICENSE) kapsamında, hiçbir garanti verilmeden olduğu gibi sunulur. Bulunduğun yerdeki yasalara ve kullandığın ağın kurallarına uymak dahil, yazılımın kullanımından doğan sorumluluk kullanıcıya aittir.

Bağımsız bir projedir. Discord Inc. ile bağlantısı yoktur ve onun tarafından onaylanmamıştır. Discord, sahibinin ticari markasıdır.

[MIT](LICENSE) © 2026 Kaan-Mert

<sub>Geliştirme sürecinde Claude, Codex ve Gemini araçlarından yararlanıldı.</sub>
