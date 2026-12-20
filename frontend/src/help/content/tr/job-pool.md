---
key: job-pool
title: Bakım iş havuzu
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read, maintenance.write, maintenance.history.read, maintenance.job.approve]
related: [maintenance-history, work-order-center, running-hours-meter]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Geminin bakım işlerini gösterir: işin ne olduğu, ne zaman tekrarlandığı, ne gerektirdiği ve hangi bakım planlarında kullanıldığı. İş taslak olarak başlar. Onu başka bir kişi yayımlar.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** bakım işlerini tanımlamak ve kullanımını görmek için.

## Başlamadan önce
- Ekipman ve bakım okuma yetkisi (`equipment.read`, `maintenance.read`) gerekir. İş yazmak için `maintenance.write`, yayımlamak ve kullanımdan kaldırmak için `maintenance.job.approve`, işin geçmişi için `maintenance.history.read` gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; **Gemi** sütunu ve süzgeciyle daraltabilirsiniz.

## Adım adım
1. Bir satırı çift tıklayın ya da seçip **Görüntüle**'ye basın; o iş açılır. **Düzenle** içeriğini açar.
2. İşi koduyla veya başlığıyla arayın.
3. **Bakım planları** sütunundaki plana basarak planı açın.
4. Yeni iş için **Yeni** düğmesine basın, **Kod** ve **Başlık** yazın, bildiklerinizi doldurun ve **Taslağı kaydet** düğmesine basın. Taslak eksik olabilir.
5. Ekipman, görev, yeterlilik, yedek ve kontrol listesini adıyla seçin. Süreyi saat olarak girin.
6. Bir işi değiştirmek için açın ve **İş içeriğini düzenle** düğmesine basın. Yayımlanmış işteki değişiklik yeni bir taslaktır. Başka bir kişi taslağı yayımlayana kadar yayımlanan içerik geçerli kalır ve **Geçerli** olarak gösterilir.
7. İşi yazmamış bir kişi işi açar, okur, gerekçe yazar ve **Yayımla** veya **Kullanımdan kaldır** düğmesine basar.
8. **İşin geçmişi** düğmesiyle her kayıtlı revizyonu, kararını, gerekçesini ve kişinin rolünü okuyun.

## Durumlar ne anlama gelir
- **Plan yok:** iş henüz bir bakım planında kullanılmıyor.
- **Taslak / Yayımlandı / Kullanım dışı / Yerine yenisi geçti:** iş içeriğinin durumu. **Yerine yenisi geçti**, önceki bir yayındır. **Yayımlamadan önce eksik olanlar** açık kalan cevapları listeler.
- **Vadesi geldi / Vadesi gelmedi / İnceleme gerekli:** planın sunucuda hesaplanan durumu.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Yazdığınız veya değiştirdiğiniz işi yayımlayamazsınız. Kaydedilmiş işin kodu ve başlığı değişmez; iş silinmez.
- Bir işi yayımlamak iş emri açmaz, işi serbest bırakmaz ve izin vermez.

## Sorun olursa
- **Bağlı kayda erişiminiz yok:** ileti alanın adıyla başlar. O bağlantıyı yeniden seçin; taslağın geri kalanı korunur.
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
