# Yayın kontrol listesi

## 1. Kaynağı kontrol et

- [ ] Pencereyi iki dilde, gündüz ve gece görünümünde, farklı ölçeklerde ve yüksek karşıtlıkta gerçek ekranda kontrol et.
- [ ] Proje sürümüyle [sürüm notlarını](../CHANGELOG.md) eşleştir. Daha önce yayımlanan bir numarayı farklı bir paket için kullanma.
- [ ] Temiz bir çalışma kopyasında `git ls-files` listesini incele. Çalışma notları, kişisel ayarlar, günlükler, sertifika anahtarları, ZIP ve EXE dosyaları kaynak deposunda yer almamalı.
- [ ] Betikteki kaynak listesiyle izlenen dosyaları karşılaştır. Özet için metinler UTF-8 ve LF biçimine getirilir. Kaynak kimliği belgeleri ve testleri de kapsar.

## 2. Üret ve denetle

```powershell
pwsh -NoProfile -File ./surum-uret.ps1
```

| Çıktı | Kullanım |
| --- | --- |
| `Uygulama/AltigecitLite-<sürüm>-win-x64.zip` | Kullanıcının indireceği EXE, kısa kılavuz ve LICENSE |
| `Arsiv/AltigecitLite-<sürüm>-kaynak.zip` | Test edilen kaynaklar, SURUM.txt ve kaynak kimliği |
| `SURUM.txt` | SDK sürümü, test sonucu, EXE ve kaynak özetleri |
| `SHA256SUMS.txt` | İki ZIP ve SURUM.txt için SHA-256 değerleri |

- [ ] Uygulama ve kaynak ZIP’lerini aynı çalıştırmadan al. Yukarıdaki dört dosyayı boş bir klasöre koy. Güvendiğin kaynak ağacının kökünden aşağıdaki komutu çalıştır. Klasör yolunu ve sürüm numarasını gerektiği gibi değiştir.

```powershell
pwsh -NoProfile -File ./paket-dogrula.ps1 -Klasor ./indirilen -Surum 1.7.5
```

Betik dosyaları çalıştırmadan iki ZIP’i, sürüm kaydını, lisansı ve EXE özetini karşılaştırır. Ayrı bir kanaldan alınan güvenilir bir özeti veya GitHub derleme kaydını da doğrula.

- [ ] Ayrı bir Windows profilinde kurulum, kullanıcı ayarlarının korunması, normal çıkış, zorla kapatma sonrası kurtarma ve kaldırmayı dene. Denenmeyenleri sürüm notuna yaz.
- [ ] Gerçek istemci ve sağlayıcı denemelerini otomatik test sonuçlarından ayrı belirt. Özel kullanıcı verisi ekleme.

## 3. GitHub’da yayımla

İlk yayında önce depoyu herkese aç ve **Settings → Code security → Private vulnerability reporting** ayarını etkinleştir. Etiketi ondan sonra gönder.

1. Dal gönderimleri ve çekme istekleri de tam paket üretir, test eder ve Git’in izlediği dosyaları kaynak listesiyle karşılaştırır. Normal dal ve PR çalıştırmaları dosya yüklemez. **Actions → Windows → Run workflow** ile paketleri önceden indirebilirsin.
2. Onaylanan kaynağı proje sürümüyle eşleşen etikete bağla. Örneğin `v1.7.5`. Etiketi göndermeden önce depodaki sürüm etiketi oluşturma ve değiştirme izinlerini incele.
3. Etiket işlerinin başarılı olduğunu kontrol et. Etiket çalıştırmasının `altigecit-lite-win-x64` çıktısını aç. Dört dosyayı aynı klasöre alıp paket doğrulamasını tekrarla. Taslağa ayrı ayrı ekle.
4. Herkese açık depoya sürüm etiketi gönderildiğinde ek bir iş, test edilen dört dosyaya GitHub derleme kaydı ekler. Bu iş kaynak kodu çalıştırmaz. Yalnızca bu işin kimlik belirteci ve derleme kaydı yazma izni vardır. Betikler otomatik sürüm yayımlamaz.
5. Windows için indirilecek ZIP’i, .NET Desktop Runtime gereksinimini, imzasız EXE bilgisini ve bilinen sınırları belirt. Sürüm taslağını gözden geçir.

### Derleme kaydını doğrula

GitHub CLI ile indirdiğin dört dosyanın bulunduğu klasörde çalıştır. Etiket ve sürüm numarasını yayımlanan sürüme göre ayarla.

```powershell
$depo = 'Kaan-Mert/AltigecitLite'
$surum = '1.7.5'
foreach ($ad in "AltigecitLite-$surum-win-x64.zip", "AltigecitLite-$surum-kaynak.zip", 'SURUM.txt', 'SHA256SUMS.txt') {
    gh attestation verify $ad --repo $depo --source-ref "refs/tags/v$surum" --signer-workflow "$depo/.github/workflows/windows.yml" --deny-self-hosted-runners
    if ($LASTEXITCODE) { throw "Derleme kaydı doğrulanamadı $ad" }
}
```

Yerel üretimler, elle başlatılan iş akışları ve özel depolar bu iş akışında derleme kaydı almaz. Kaynak arşivi üretim zamanını içerir. Farklı çalıştırmaların paket ve özetlerini karıştırma.

[GitHub derleme kayıtları](https://docs.github.com/en/actions/how-tos/secure-your-work/use-artifact-attestations/use-artifact-attestations) · [GitHub CLI doğrulaması](https://cli.github.com/manual/gh_attestation_verify)
