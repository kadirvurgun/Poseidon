---
key: running-hours-meter
title: Çalışma saati ve sayaç kayıtları
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read]
related: [condition-monitoring, job-pool, asset-reliability]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Geminin çalışma saati sayaçlarını, son okumalarını ve okuma geçmişini gösterir. Yetkili kullanıcı aynı sayfadan yeni okuma kaydeder.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** sayaçları kaydetmek ve izlemek için.

## Başlamadan önce
- Ekipman ve bakım okuma yetkisi (`equipment.read`, `maintenance.read`) gerekir. Okuma kaydı için ölçüm yazma yetkisi (`maintenance.measurement.write`) gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; tek gemi için listenin üstündeki **Gemi** alanını kullanın.

## Adım adım
1. Sayacın veya ölçüm noktasının satırını bulun. Okuma düzenlenmez ve silinmez; yanlış okumadan sonra yeni okuma girilir.
2. Sayaç koduna basarak okuma geçmişini açın.
3. Yeni kayıt için **Ekipman seçin** listesinden ekipmanı seçin.
4. Sayacı, değeri ve ölçüm zamanını girip **Okumayı kaydet** düğmesine basın.
5. Listeyi tazelemek için **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Değişim:** önceki okumayla fark.
- **Güncellik yapılandırılmamış:** bu sayaç için onaylı bir güncellik süresi yok.

## Yapamazsınız / dikkat
- Çalışma saati sayacı geriye gidemez; sunucu azalan değeri reddeder.
- Okumalar kullanıcı beyanıdır; doğrulanmış sayılmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
