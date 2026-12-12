---
key: maintenance-history
title: Bakım geçmişi
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read, workorder.read]
related: [work-order-center, job-pool, asset-reliability]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bağımsız doğrulanmış veya kapatılmış iş emirlerini, yapılan iş, bulgular, kullanılan parçalar ve kanıt sayısıyla listeler.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** geçmiş bakımı ekipman ve dönem bazında incelemek için.

## Başlamadan önce
- Ekipman, bakım ve iş emri okuma yetkisi (`equipment.read`, `maintenance.read`, `workorder.read`) gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; **Gemi** sütunu ve süzgeciyle daraltabilirsiniz.

## Adım adım
1. Bir satırı çift tıklayın ya da seçip **Görüntüle**'ye basın; kayıt kendi gemisinin sayfasında açılır.
2. Dönemi **Başlangıç** ve **Bitiş** ile daraltın.
3. **Ara** kutusuyla iş emri, ekipman, iş veya bulgu arayın.
4. İş emrinin kaydı için iş emri bağlantısına basın.

## Durumlar ne anlama gelir
- **Doğrulandı / Kapatıldı:** işi yapmayan bir kişinin kayıtlı kararı.
- **Tekrarlayan arıza: Bilinmiyor:** arıza modu kaydedilmediği için hesaplanamaz.
- **Kanıt:** dosya sayısı + okuma sayısı.

## Yapamazsınız / dikkat
- Gönderilmiş ama doğrulanmamış iş burada görünmez.
- Bitiş tarihi beyan edilmemiş bir kaydın yerine doğrulama zamanı yazılmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
