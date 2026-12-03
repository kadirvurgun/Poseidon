---
key: job-pool
title: Bakım iş havuzu
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read]
related: [maintenance-history, work-order-center, running-hours-meter]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Geminin beyan edilmiş bakım işlerini ve her işi kullanan bakım planlarını gösterir. Planın tetikleyicisi, aralığı ve sonraki vadesi işin yanında görünür.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** bakım işlerini tanımlamak ve kullanımını görmek için.

## Başlamadan önce
- Ekipman ve bakım okuma yetkisi (`equipment.read`, `maintenance.read`) gerekir. İş eklemek için ayrıca bakım yazma yetkisi gerekir.
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.

## Adım adım
1. Listeden gemiyi seçin.
2. İşi koduyla veya başlığıyla arayın.
3. **Bakım planları** sütunundaki plana basarak planı açın.
4. Yeni iş için **Kod** ve **Başlık** yazıp **İş ekle** düğmesine basın.

## Durumlar ne anlama gelir
- **Plan yok:** iş henüz bir bakım planında kullanılmıyor.
- **Vadesi geldi / Vadesi gelmedi / İnceleme gerekli:** planın sunucuda hesaplanan durumu.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Kaydedilmiş bir iş bu sayfada değiştirilmez veya silinmez.
- İş eklemek iş emri açmaz ve izin vermez.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
