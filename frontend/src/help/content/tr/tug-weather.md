---
key: tug-weather
title: Römorkaj hava durumu
roles: [Tug Master, Tug Operations Coordinator, Shore Operations]
permissions: [mode.tug, tug.read, tug.write]
related: [tug-readiness, tug-assignment, towage-risk-briefing]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir römorkaj işi için hava tahminini veya gözlemi, adını yazdığınız bir kaynaktan kaydedersiniz. Römorkör hazırlık kontrolü, işin planlanan süresi için doğrulanmış kayıtları okur. POSEIDON havayı kendisi almaz ve bu sayfa asla GO vermez: kararı atanmış Tug Master verir.

## Kim kullanır
- **Römorkör operasyon koordinatörü / Kıyı operasyon:** tahminleri yazar ve düzeltir.
- **İkinci kişi:** kaydı kaynağıyla karşılaştırır, doğrular veya geri gönderir. Kaydı yazan ya da düzelten kişi bunu yapamaz.
- **Tug Master:** gemide gözlenen havayı yazar ve karardan önce kontrolü okur.

## Başlamadan önce
- Römorkaj işi kayıtlı olmalıdır. Sayfayı görmek için römorkör okuma, yazmak için römorkör yazma yetkisi gerekir.
- Şirket kuralları sayfasında onaylı **Römorkaj hava sınırları** olmalıdır: her iş türü için rüzgâr, hamle, dalga, görüş ve akıntı sınırı, bir kaydın ve bir gözlemin en çok kaç dakika eski olabileceği ve gözlemin başlangıca ne kadar yakın yapılması gerektiği. Bir kişi girer, başka bir kişi onaylar. Bunlar yoksa kontrol Bilinmiyor kalır.

## Adım adım
1. **Operasyon hazırlık kapısı** sayfasının Hava durumu satırından **Hava durumu kayıtları** bağlantısını açın veya bu sayfada sütun süzgeçlerinden gemi ve iş seçin.
2. **Yeni** düğmesine basın; römorkaj işini ve türü seçin: öngörü veya gözlem.
3. Kaynağın adını, yayın zamanını ve geçerli olduğu süreyi girin. Saatler yerel saatinizdir.
4. Değerleri girin. Kaynağın vermediği değeri boş bırakın.
5. **Kaydet** düğmesine basın. Kayıt taslaktır ve henüz sayılmaz.
6. Başka bir kişi kaydı açar, kaynağıyla karşılaştırır, gerekçe yazar ve **Doğrula** veya geri gönderme düğmesine basar.
7. **Planlanan sürenin kontrolü** bölümünü görmek için süzgeçten işi seçin.
8. Bir değer yanlışsa kaydı açın, **Düzelt** düğmesine basın ve gerekçe yazın. Önceki sürüm **Geçmiş** bölümünde kalır; yeni sürüm yeniden doğrulanmalıdır.
9. Kayıt başka bir işe aitse **Geri çekme iste** düğmesine basın ve gerekçe yazın. Kayıt sayılmaya devam eder. Geri çekmeyi istememiş ve kaydı yazmamış başka bir kişi kaydı açar, **Geri çekmeyi onayla** veya **Kaydı koru** düğmesini seçer.

## Durumlar ne anlama gelir
- **Geçti:** izin verilenden eski olmayan doğrulanmış öngörüler planlanan sürenin tümünü kapsıyor, başlangıca yeterince yakın doğrulanmış güncel bir gözlem var ve her değer onaylı sınırlar içinde. Sınıra eşit değer sınır içindedir.
- **Kaldı:** bir değer sınırın üstünde veya görüş sınırının altında.
- **Bilinmiyor:** sürede boşluk, güncel gözlem eksikliği, doğrulama bekleyen veya çok eski kayıt, boş değer veya eksik sınır var.
- **Taslak / Doğrulandı / Geri gönderildi / Geri çekildi:** kontrol yalnız doğrulanmış kaydı kullanır.
- **Geri çekme istendi:** biri kaydın kaldırılmasını istedi. Başka bir kişi onaylayana kadar eskisi gibi sayılır; bu sürede kimse onu düzeltemez veya doğrulayamaz.
- **Bu römorkörün aynı zamandaki başka bir isteği için kötü hava kaydı var:** işin önceki sürümü veya römorkörün başka bir işi için yazılmış kötü hava asla atlanmaz. Aynı bölgede veya aynı yerdeyse tam sayılır. Bu iş için başka bir yerdeyse kontrol Bilinmiyor kalır.
- **Güncel iş için geçerli değil:** kayıt yazıldıktan sonra iş değişti veya bölgesi farklı. Havayı güncel iş için yeniden yazın.
- **İzin verilenden eski:** yayın zamanından bu yana şirketin izin verdiğinden fazla dakika geçti.

## Yapamazsınız / dikkat
- Kayıt silinemez. Düzeltin veya geri çekilmesini isteyin. Tek kişi, doğrulanmamış olanı da içinde olmak üzere hiçbir kaydı tek başına kaldıramaz.
- Kötü havanın geri çekilmesini isteyen veya onaylayan kişi o iş için GO veremez. Doğrulanmış bir değeri gizleyen düzeltme, ikinci bir kişi doğrulayana kadar Bilinmiyor kalır.
- Aynı süre için birden çok kaynak veya yer kayıtlıysa en kötü değer sayılır. Aynı kaynak, yer ve türün yalnız en yeni yayını sayılır.
- Farklı yerlerin değerleri birbirini tamamlamaz.
- Gözlem yalnız görüleni anlatır. Yayın zamanından sonrasını kapsayamaz.
- Yazdığınız veya düzelttiğiniz kaydı, bütün yetkileriniz olsa da doğrulayamazsınız.

## Sorun olursa
- **"İşaretli alanları kontrol edin":** işaretli alanı düzeltin. Geçerlilik başladıktan sonra biter ve en çok 16 gün sürer; hamle rüzgârdan düşük olamaz.
- **"Kaydı başka biri değiştirdi":** sayfayı yenileyin ve yeni değerlere bakın.
- **Kayıt olduğu halde Bilinmiyor:** **Planlanan sürenin kontrolü** altındaki nedenleri okuyun. Boşluğu, eski kaydı, eksik değeri veya eksik sınırı söyler.

## İlgili sayfalar
