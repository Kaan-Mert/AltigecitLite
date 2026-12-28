# Sürüm notları

## 1.7.7

- Discord yeniden başlatılırken kısa ömürlü bir süreç araya girerse Discord kapalı kalmıyor.
- Lite, açık bir hata penceresi yüzünden kapanmayı bekletmiyor.
- Lite kapanıyorsa henüz kapatmadığı Discord’a dokunmuyor.
- Başarısız kurulum geri alınırken ya da Lite kaldırılırken başka bir programın değiştirdiği dosya silinmiyor ve üzerine yazılmıyor.
- Discord’u yeniden başlatma, kurulum, kaldırma ve proxy ayarı artık her adımında çıkarılan aksiliklerle deneniyor (3.400’den fazla durum).
- README, kılavuz ve hata formu netleştirildi. Hata formu ve dosya doğrulama anlatımı artık İngilizce de var.

## 1.7.6

- Discord yeniden başlatılırken Lite kapatılırsa Discord kapalı kalmıyor. Lite önce Discord’u açıyor, sonra kapanıyor.
- Discord’dan kendin çıktıysan otomatik yakalama onu geri açmıyor.
- Süresinde kapanmayan Discord için yanlışlıkla “yeniden denenecek” denmiyor.
- Kurulum, beklerken başka bir programın değiştirdiği dosyanın üzerine yazmıyor.
- Kurulumdan sonraki açılışta ikinci bir pencere çıkarsa onu okurken de süre dolmuyor.
- README ve kılavuzdaki fazla kesin ifadeler düzeltildi.

## 1.7.5

- Discord kapatıldıktan sonra otomatik yakalama kapatılırsa Discord kapalı kalmıyor, yeniden açılıyor.
- Virüs tarayıcısı yeni bir kısayolu ya da site listesini kısa süre açık tutarsa kurulum durmuyor, yeniden deniyor.
- Kurulum penceresi X ve Esc ile kapatılabiliyor. Güncellemede düğme “Güncelle” yazıyor.
- Altıgeçit Lite yönetici olarak açıkken kurulum ve kaldırma çökmüyor, uygulamanın açık olduğunu söylüyor.
- “Discord’u aç” ve “Kaydet” düğmelerinde klavye odağı görünüyor.
- IP adresine ya da bozuk bir ada yapılan istekler bağlantı kurulmadan reddediliyor.
- Kullanıcı adında ’ gibi bir tırnak olduğunda kaldırma sonrası geçici dosyalar da siliniyor.

## 1.7.4

- README üç adımda kurulum anlatıyor, indirme düğmesi son sürümün sayfasını açıyor.
- Kurulum penceresi, eski Altıgeçit kurulu değilse ondan söz etmiyor.
- Kaynak kodu `src` klasörüne taşındı, belgeler kısaltıldı. Bağlantı ve Discord davranışı değişmedi.

## 1.7.3

- Gündüz ile gece arasındaki geçişte başlığın arkası artık bir anda kararmıyor.

## 1.7.2

- README yenilendi, gösterim ve sorumluluk reddi eklendi.

## 1.7.1

- Yeni açılan Discord, görüşme yokken görüşmede sanılıp bırakılmıyor. Discord açılırken kısa süreli UDP bağlantıları kurabiliyor. Lite artık bağlantının sürüp sürmediğine bakıyor.
- Discord açılırken gösterilen gereksiz “yeniden başlatılamadı” bildirimi kaldırıldı.

## 1.7.0

- Türkçe ve İngilizce arayüz. İlk dil Windows’un görüntüleme dilinden seçilir, alttaki düğmeyle değişir.
- Windows 11 başlık çubuğu gökyüzünün rengini izler.
- Tanılama ve kopyalanan özet seçilen dilde hazırlanır.

## 1.6.x

- Ayrıntılar paneli ekranın yenileme hızına uyar. Günlük yenilenirken seçili metin ve okunan satır korunur.
- Windows proxy ayarı geri yüklenemezse yeniden denenir ve kurtarma kaydı korunur.
- Önceki proxy ayarı Windows hesabına bağlı olarak şifrelenir.
- Paylaşılabilir özetteki program adları yalnızca tanınan türlerden üretilir.
- Klavye, yüksek karşıtlık ve ölçekleme iyileştirmeleri.

## 1.5.5

- Lite’ın ilk sürümü: gündüz ve gece görünümü, uygulama içi site listesi, tanılama ve bağlantı yardımı.
