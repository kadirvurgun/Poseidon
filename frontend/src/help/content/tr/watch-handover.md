---
key: watch-handover
title: Vardiya devri
roles: [Master, Crew / OOW, Chief Engineer]
permissions: [directory.read]
related: [operations-workspace, deck-daily-log, engine-daily-log, watchkeeping]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Vardiya devri sayfasında devreden zabit bir **devir kaydı** hazırlar ve sunar; devralan zabit bu kaydı kabul eder veya geri gönderir. Sayfa ayrıca güverte ve makine jurnallerine yazılan devir notlarını gösterir.

## Kim kullanır
- **Master ve Chief Officer:** güverte devirlerini hazırlamak, devralmak ve gözden geçirmek için.
- **Chief Engineer:** makine devirlerini hazırlamak, devralmak ve gözden geçirmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.
- Devir kaydını görmek için `operations.watch.read`, hazırlamak için `operations.watch.prepare`, kabul etmek veya geri göndermek için `operations.watch.accept` yetkisi gerekir. Yazmak için gemi düzenleme kapsamınızda olmalıdır.
- Zabitleri adlarıyla seçmek için personel okuma yetkisi gerekir.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kayıtlarını **Gemi** sütunuyla bir listede gösterir. Tek gemiye bakmak için listenin üstündeki **Gemi** alanından gemiyi seçin; gemi otomatik seçilmez. Bir satırı açmak veya **Görüntüle** kaydı okunur hâlde açar; **Düzenle** yalnız açık taslakta görünür. Sunulmuş veya kabul edilmiş devir silinmez. **Kaydı iptal et** (gerekçeyle) hiç kabul edilmemiş ve hiç geri gönderilmemiş taslakta çıkar. Devralan zabitin geri gönderdiği devir onun kararını taşır ve kalır: düzeltip yeniden sunun.
2. **Yeni** düğmesine basın, sorulursa gemiyi seçin, alanları doldurup **Kaydet** düğmesine basın. Yazılacak bir şey yoksa "yok" yazın. Saatler UTC'dir.
3. Eksik alan kalmayınca kaydı kontrol edip **Devri sun** düğmesine basın. Başlamamış bir vardiya sunulamaz.
4. Devralan zabit kendi hesabıyla kaydı açar, daimi emirleri okuduğunu işaretler ve **Devri kabul et** düğmesine basar. Eksik veya yanlış varsa gerekçe yazıp **Geri gönder** düğmesini kullanır.
5. Kabul edilmiş bir kayıtta yanlış varsa **Düzeltme başlat** düğmesine basıp gerekçe yazın. Yeni sürüm için iki imza yeniden gerekir.
6. Bir gemi seçiliyken listenin altında jurnal devir notlarını okuyun. **Metin burada kısaltıldı** uyarısı varsa kaydı açın.

## Durumlar ne anlama gelir
- **Taslak:** kayıt hazırlanıyor; devir yapılmadı.
- **Sunuldu:** devralan zabitin imzası bekleniyor.
- **Geri gönderildi:** devralan zabit gerekçe yazarak kaydı geri verdi.
- **Kabul edildi:** iki farklı hesap imzaladı. Bu sürüm bir daha değişmez.
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Kayıt okunamadı:** jurnal alanları çözülemedi; kaydı sahibi olan ekranda açın.

## Yapamazsınız / dikkat
- Herhangi bir zamanda yazdığınız, sunduğunuz veya düzelttiğiniz devri kabul edemez veya geri gönderemezsiniz; önceki bir kabulden önce yazmış olsanız da.
- Devri yalnız bir kişiye ait hesap sunabilir, kabul edebilir, geri gönderebilir veya düzeltebilir.
- Kabul, devralan zabitin imzasıdır. Ürün dinlenme saatlerini, görev planını ve teknik durumu bu kayıtla karşılaştırmaz; göreve uygunluğu kanıtlamaz.
- Jurnaldeki devir notu, kabul edilmiş bir devir değildir.
- Vardiyayı gemideki usule göre devredin. Kayıt, çalışma ve dinlenme kaydına veya jurnale yazmaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
