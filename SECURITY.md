# Güvenlik ve gizlilik

## Neye erişir?

- Yerel dinleyici IPv4 geri döngü adresinde çalışır. Bilgisayardaki diğer süreçler de bağlantı isteyebilir. Bu yüzden alan adı, port ve hedef kontrolleri proxy içinde de uygulanır.
- Windows kullanıcısının otomatik proxy adresi değiştirilir. Önceki değer yerel bir kurtarma dosyasına yazılır. Uygulamayı zorla kapatmak bu ayarı geçici olarak geride bırakabilir. Uygulamayı yeniden açıp normal yoldan kapat. Başka bir proxy kullanıyorsan ayarları silmeden önce sahibini doğrula.
- Discord takibi Windows süreç bilgilerini, komut satırını ve seçili proxy değişkenlerini değerlendirmek için ilgili sürecin belleğini okuyabilir. Otomatik yakalamayı kapatmak periyodik taramayı durdurur. Elle açma ve Tanılama ayrıca kontrol yapabilir.
- Güncelleme sonucunu yorumlamak için yerel Discord günlüğü okunur. Tanılama özeti zaman, sürüm, bağlantı sayıları ve hata türleri içerebilir. Panoya kopyaladıktan sonra paylaşmadan önce incele.
- Uygulama VPN işlevi sunmaz. Windows proxy kurallarını atlayan istemciler, otomatik doğrudan bağlantı ve UDP için gizlilik garantisi yoktur. DNS hizmetleri ve sınırlamalar [teknik belgede](docs/TEKNIK.md) açıklanır.

## Otomatik proxy yedeği

Lite, Windows ayarını değiştirmeden önce geçerli PAC adresini ve gerekli bayrakları Windows DPAPI ile mevcut kullanıcı hesabına bağlı olarak korur. Geçici dosyayı diske yazıp geri açar ve içeriğini karşılaştırır. Doğrulama başarısız olursa Windows ayarını değiştirmez. Normal geri yüklemeden sonra etkin yedek silinir.

- Koruma Lite’ın kurtarma dosyası içindir. Windows’un kendi ayarlarını, kişisel site listesini veya aynı hesapla çalışan diğer programlara karşı hesabın tamamını korumaz.
- Eski iki metin biçimi okunur. Bir sonraki başarılı etkinleştirmede korumalı kayıt yazılır. Eski bir sürüme dönmeden önce Lite’ı çarpıyla kapat ve önceki ayarının geri geldiğini kontrol et. Eski sürümler yeni yedeği okuyamaz.
- Windows hâlâ Lite’ı gösterirken korumalı kayıt açılamazsa açılış ve kaldırma durur. Yedeği silmeden, oluşturulduğu hesapla yeniden dene. Kurumsal bir ayarın varsa ağ yöneticinden destek al.
- Ayrı tutulan kurtarma dosyaları kaldırma sırasında silinmez. Konumları kaldırma sonucunda gösterilir. Eski sürümlerden kalmış yedeklerde açık adres bulunabilir. Dosyaları paylaşma. Önceki ayarının doğru olduğunu ve dosyalara artık gerek kalmadığını doğrulamadan silme.

## Sorun bildirimi

Güvenlik açığını [özel bildirim formuyla](https://github.com/Kaan-Mert/AltigecitLite/security/advisories/new) ilet, herkese açık kayda yazma. Kişisel yolları, ham günlükleri, PAC adreslerini, ortam değişkenlerini, kullanıcı kimliklerini veya oturum verilerini paylaşma.

Bildirime sürümü, Windows mimarisini, beklenen ve gözlenen davranışı ekle. Başka kullanıcıların verilerini veya gerçek sistemleri riske atmadan geçici bir profil ve örnek verilerle doğrulama yap.

Sıradan bir hata için herkese açık kayda yalnızca sürümü, hata türünü ve tekrar adımlarını yaz. Kişisel veri içeren ekran görüntüsü, tam rapor veya ham günlük paylaşma. Panoya kopyalanan özeti paylaşmadan önce gözden geçir.

## Paket doğrulama

EXE dijital olarak imzalanmamıştır. ZIP içinde bulunan özet tek başına yayıncı kimliğini kanıtlamaz. Güvenlik yazılımını açık tut.

Etiketli bir yayın için GitHub derleme kaydı varsa [yayın kılavuzundaki](docs/YAYIN.md) komutla ZIP dosyasının hangi depoda ve iş akışında üretildiğini kontrol et. Windows imzası ve derleme kaydı farklı kontrollerdir.

1. Güvendiğin ayrı bir kanaldan sürümün `SHA256SUMS.txt` ve `SURUM.txt` dosyalarını edin.
2. `Get-FileHash -Algorithm SHA256 .\AltigecitLite-1.7.4-win-x64.zip` sonucunu `SHA256SUMS.txt` içindeki aynı adlı satırla karşılaştır. Özet farklıysa ZIP dosyasını açma.
3. Paketi boş bir klasöre çıkar. O klasörde `Get-FileHash -Algorithm SHA256 .\AltigecitLite.exe` sonucunu `SURUM.txt` içindeki EXE satırıyla karşılaştır. Fark varsa çalıştırma.
