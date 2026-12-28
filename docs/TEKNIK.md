# Teknik belge

Altıgeçit Lite’ın nasıl çalıştığını ve sınırlarını anlatır. Kurulum ve günlük kullanım için [README](../README.md) yeterlidir.

## İlk mesajı bölmek

HTTPS’te içerik şifrelidir, ama ECH kullanılmıyorsa ilk mesaj (ClientHello) gidilen sitenin adını açık taşır. Buna SNI denir. DPI yapan bir ağ bu ada bakıp bağlantıyı kesebilir. TLS bir mesajın birden çok kayda, TCP de verinin birden çok pakete bölünmesine izin verir. Sunucu parçaları birleştirir.

```
Tarayıcı / Discord güncelleyicisi
      │  "ornek.com'a bağlan"
      ▼
Altıgeçit Lite (127.0.0.1:8881)
      │  1. Adresi şifreli DNS ile sorar
      │  2. İlk mesajı site adının ortasından böler:  [...orn] [ek.com...]
      ▼
Hedef sunucu ── parçaları birleştirir, bağlantı normal sürer
```

İlk mesajdan sonra veri iki yöne olduğu gibi aktarılır. Yöntemler sırayla denenir ve her denemede sunucunun sıradaki adresine gidilir. İşe yarayan yöntem, Lite kapanana ya da ağ değişene kadar hatırlanır.

| Yöntem | Ne yapar? |
| --- | --- |
| `Kayit` | Mesajı iki TLS kaydına böler |
| `Bol` | Mesajı iki TCP paketine böler |
| `KayitBol` | İkisini birlikte uygular |
| `Ters` | İlk parçayı yolda düşürür, sırayı bozar |

## Hangi trafik Lite’tan geçer?

Lite açıkken Windows’un otomatik proxy betiği (PAC) listedeki siteleri yerel proxy’ye, diğerlerini doğrudan bağlantıya yönlendirir. Önceden etkin başka bir betik varsa değiştirmeden önce izin istenir. Lite kapanınca önceki Windows proxy ayarı geri yüklenir. Önceden bir ayar yoksa bütün siteler doğrudan bağlanır.

Lite’a doğrudan bağlanan programlar da aynı kurallara uyar:

- Yalnızca listedeki siteler ve 443, 2053, 2083, 2087, 2096, 8443 portları açıktır.
- Bilgisayarın kendisine, modeme ve ev ağındaki cihazlara bağlantı kapalıdır. Listede `*` olsa bile.
- TLS’te görünen sunucu adı, programın proxy’den istediği adla aynı olmalıdır.
- Bağlantı isteği ve ilk TLS mesajı için onar saniye süre vardır. Aynı anda en fazla 512 bağlantı açılır.

Site listesinde `site.com`, `https://www.site.com/sayfa` ve `*.site.com` aynı kapsamdadır. Uluslararası adlar Punycode ile yazılır.

**DNS:** Lite’tan geçen sitelerin adresi HTTPS üzerinden Cloudflare’e (`1.1.1.1`), oradan cevap gelmezse Google’a (`8.8.8.8`) sorulur. Diğer siteler Windows’un kendi DNS ayarıyla çözülür.

## Hatalar sekmesi ne diyor?

| Yazan | Anlamı |
| --- | --- |
| listede yok, engellendi | Site `siteler-lite.txt` listesinde değil |
| portuna izin yok, engellendi | Site listede ama port kapalı |
| yerel ağ adresine gidiyor, engellendi | Adres ev ağına ya da bu bilgisayara gidiyor |
| geçerli TLS sunucu adı yok / uyuşmuyor | İlk mesajdaki ad okunamadı ya da istenen addan farklı |
| DNS çözümlemesi başarısız | Ad bulunamadı ya da 1.1.1.1 ve 8.8.8.8’e ulaşılamadı |
| hedef sunucu cevap vermedi | Sunucuya bağlanılamadı |
| cevap gelmedi, 4 yöntem de denendi | Büyük olasılıkla DPI engeli ya da ağ sorunu |
| TLS el sıkışması bitmeden sunucu tarafı bağlantıyı kesti | DPI ya da ağ sorunu olabilir |
| program TLS el sıkışması sırasında uyarı gönderip bitirdi | Program sertifikayı kabul etmemiş ya da TLS uyumsuz olabilir |
| DNS’e ulaşılamadı, süresi dolmuş adres kullanılıyor | En fazla 24 saat önce süresi dolmuş adres deneniyor |

Satırın sonunda bağlantıyı açan program yazar. “Sunucu yanıt verdi” yalnızca sunucunun cevap vermeye başladığını gösterir.

**Bağlantının sonucu** TLS kayıtlarının 5 baytlık başlığından anlaşılır, içerik okunmaz. TLS 1.2’de iki yönde el sıkışma kaydı, TLS 1.3’te iki yönde şifreli kayıt aranır. TLS 1.3’te sunucunun reddi de şifreli gittiği için el sıkışmasının kabul edilip edilmediği dışarıdan görülemez. Emin olunamayan sonuç “bilinmiyor” yazılır.

**Panoya kopyala** her zaman paylaşılabilir özeti alır: klasör yolu, süreç numarası, eklediğin siteler ve tanınmayan program adları bulunmaz. **Yerel ayrıntılar** kutusu bunları yalnızca ekranda gösterir.

## Discord neden ayrıca ele alınıyor?

Discord’un güncelleyicisi PAC betiğine bakmaz. Sırasıyla `HTTPS_PROXY` değişkenine, Windows’ta elle girilen proxy’ye ve `ALL_PROXY` değişkenine bakar. Ortam değişkenleri program başlarken verildiği için Lite, yeni açılan Discord’u kapatıp doğru değişkenlerle yeniden açar. Değişkenler Windows’a yazılmaz.

**Hangi Discord açılır?** Çalışan Discord’un yapısı (klasik ya da Phoenix) korunur. Discord kapalıysa Discord başlatıcısının son 30 gündeki seçimine, o da yoksa kurulu tek yapıya bakılır. Belirsizse hiçbir şey kapatılmaz.

**Kapatmadan önceki kontroller:**

- Yalnızca bu Windows oturumunda, bu kullanıcının, `%LOCALAPPDATA%\Discord` içinden çalışan süreçler kapatılır. Yol ve açılış zamanı kapatmadan hemen önce yeniden doğrulanır.
- Otomatik yakalama yalnızca yeni açılan Discord’a uygulanır. Lite oturumla birlikte başladıysa son 3 dakikada açılan Discord da kapsama girer.
- Discord güncelleme kuruyorsa bitmesi beklenir. Güncelleme başlatıcısı hiçbir zaman kapatılmaz.
- Discord’un açık UDP soketi varsa görüşme olabilir, dokunulmaz. Açılışta kısa ömürlü soketler de görüldüğü için soket yaklaşık üç saniye sürerse Discord bırakılır ve uyarı gösterilir.
- Üç dakikada en fazla üç otomatik yeniden başlatma yapılır.
- Çalışan Discord’un belleğinden yalnızca dört proxy değişkeni alınır, gerisi atılır.

Lite tam bu sırada kapatılırsa önce Discord’u kendi proxy değişkenlerini eklemeden yeniden açar, sonra kapanır.

**Discord’u aç** düğmesi, açık bir Discord varsa önce sorar. Elle yeniden başlatma görüşmeyi kesebilir.

## Kurulum ve geri dönüş

1. Mevcut dosyalar, kısayollar ve kayıtlar okunur.
2. Yeni EXE yan dosyaya yazılıp doğrulanır, eskisi yedeklenir ve yenisi tek adımda yerine konur.
3. Yeni sürüm, penceresi çalışınca “hazır” sinyali verir. Sinyal vermeden beklenmedik biçimde kapanırsa değişiklikler geri alınır ve eski sürüm açılır. Geri alınamayan bir şey kalırsa adı gösterilir. Yeni sürüm açılamama nedenini kendisi söylediyse (ör. port dolu) ya da 15 saniyede açılmadıysa dosyalara dokunulmaz.

Kaldırırken önce Windows’un proxy ayarı geri alınır. Alınamazsa hiçbir şey silinmez. Program dosyalarını, kaldırıcı kapandıktan sonra geçici klasördeki bir yardımcı siler. Yalnızca Lite’ın bilinen dosyaları silinir, tanınmayan dosyalara dokunulmaz.

## Bilgisayarda neler saklanır?

| Yer | İçerik |
| --- | --- |
| `%LOCALAPPDATA%\Programs\AltigecitLite` | Program ve düzenlediysen `siteler-lite.txt` |
| `%LOCALAPPDATA%\AltigecitLite` | Tema, dil ve yakalama tercihleri; Lite açıkken [korumalı proxy yedeği](../SECURITY.md#otomatik-proxy-yedeği) |
| Windows kayıt defteri (HKCU) | Uygulamalar listesindeki kayıt ve istersen Windows ile başlatma |

Bağlandığın siteler diske yazılmaz. Penceredeki kayıtlar bellekte durur ve kapanınca silinir.

## Sınırlar

- VPN değildir. İnternet sağlayıcın hangi IP’ye bağlandığını görür.
- Yalnızca HTTPS ve IPv4 içindir. IP adresinden yapılan engelleri aşamaz.
- ECH kullanan bir bağlantıda görünen ad farklı olur ve bağlantı kapanır.
- Discord’un sesi UDP ile doğrudan gider, Lite’tan geçmez.
- Yönetici olarak çalışan Discord’u kapatamaz.
- Windows 11 x64 üzerinde deneniyor. Phoenix istemcisi, yönetici olarak çalışan Discord, farklı internet sağlayıcıları ve .NET kurulu olmayan temiz bir bilgisayar henüz denenmedi.
- Görev Yöneticisi’nden sonlandırılırsa proxy ayarı o an geri dönmez. Lite’ı açıp çarpıyla kapatınca döner.
- Kurumsal ağlarda proxy betiğini değiştirmeden önce ağ yöneticine danış.

## Kaynak kodu

| Dosya (`src/`) | Görevi |
| --- | --- |
| `Proxy.cs` | Yerel proxy, mesajı bölme, şifreli DNS, PAC kuralı, bağlantı sonucu |
| `SistemProxy.cs`, `WinInet.cs` | Windows proxy ayarını değiştirme, yedekleme ve geri alma |
| `Discord.cs`, `DiscordKaydi.cs`, `Surec.cs` | Discord’u yakalama ve açma, güncelleyici günlüğü, süreç bilgileri |
| `Kurulum.cs`, `KurulumIslemi.cs`, `GuvenliDosya.cs`, `KayitDefteri.cs`, `Baslangic.cs` | Kurulum, geri dönüş, kaldırma ve Windows ile başlatma |
| `Program.cs`, `Manzara.cs`, `Dugme.cs`, `ListePenceresi.cs`, `BaglantiYardimi.cs`, `Dil.cs` | Pencere, çizimler, denetimler ve iki dil |
| `Tani.cs`, `Istatistik.cs`, `Kayit.cs`, `Siteler.cs` | Tanılama, sayaçlar, tercihler ve site listesi |

Geliştirirken `--sistemsiz` seçeneği Windows ayarına ve Discord’a dokunmayan bir kopya açar, `--port 9000` başka bir port kullanır. Testler için [katkı belgesine](../CONTRIBUTING.md), sürüm çıkarmak için [yayın listesine](YAYIN.md) bak.
