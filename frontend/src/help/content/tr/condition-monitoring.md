---
key: condition-monitoring
title: Durum izleme
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read]
related: [running-hours-meter, asset-reliability, defects]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Basınç, sıcaklık, titreşim ve devir ölçüm noktalarını son okuma, bant ve güncellikle gösterir.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** ekipman ölçümlerini onaylı eşiklerle izlemek için.

## Başlamadan önce
- Ekipman ve bakım okuma yetkisi (`equipment.read`, `maintenance.read`) gerekir.
- Bantlar yalnız kiracı için tanımlanmış eşik politikasından hesaplanır.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; tek gemi için listenin üstündeki **Gemi** alanını kullanın.

## Adım adım
1. Sayacın veya ölçüm noktasının satırını bulun. Okuma düzenlenmez ve silinmez; yanlış okumadan sonra yeni okuma girilir.
2. Ölçüm noktasının bandını ve güncelliğini okuyun.
3. Koda basarak okuma geçmişini açın.
4. Yeni okuma için ekipmanı seçip okumayı kaydedin.

## Durumlar ne anlama gelir
- **Yapılandırılmamış:** onaylı eşik yok; okuma normal sayılmaz.
- **Eski:** son okuma güncellik süresini geçti.
- **Doğrulanmış okuma yetersiz:** eğilim için beş doğrulanmış okuma gerekir; okumalar kullanıcı beyanı olduğu için eğilim hesaplanmaz.

## Yapamazsınız / dikkat
- Eşik değerleri bu sayfada görülmez ve değiştirilmez.
- Alarm bandı otomatik arıza veya iş emri açmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
