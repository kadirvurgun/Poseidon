---
key: reliability-analytics
title: Güvenilirlik analitiği
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, defect.read, operations.downtime.read]
related: [asset-reliability, operational-downtime, defects]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Seçtiğiniz dönem için ekipman bazında teyitli arıza, duruş süresi ve onarım süresini kayıtlardan hesaplar. Verisi yetersiz değer bilinmiyor kalır.

## Kim kullanır
- **Technical Superintendent / Chief Engineer:** sık arızalanan ekipmanı kayıtlara dayanarak incelemek için.

## Başlamadan önce
- Ekipman, arıza ve duruş okuma yetkisi (`equipment.read`, `defect.read`, `operations.downtime.read`) gerekir.
- Arızalar değerlendirilmiş, duruş kayıtları arızaya bağlı ve doğrulanmış olmalıdır.
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.

## Adım adım
1. Listeden gemiyi seçin.
2. **Başlangıç** ve **Bitiş (dahil değil)** tarihlerini girin.
3. **Hesapla** düğmesine basın.
4. Her satırın **Eksik veri** sütununu okuyun.
5. Ekipman adına basarak ekipman kartını açın.

## Durumlar ne anlama gelir
- **Teyitli arıza:** değerlendirilmiş ve teknik duruşu doğrulanmış arıza.
- **Teyit bekleyen:** değerlendirmesi veya duruş doğrulaması eksik arıza; sıfır sayılmaz.
- **Hesaplanamaz:** dönemde hesaba girecek arıza yok.
- **Bilinmiyor:** veri eksik. Çalışma saati okumaları doğrulanmadığı için MTBF hesaplanmaz.
- **Sıra:** yalnız bütün satırların verisi tamsa verilir.

## Yapamazsınız / dikkat
- Listede olmayan ekipman için arızasız sonucu çıkarmayın; yalnız bağlı duruş kaydı yoktur.
- Sayfa emniyet kararı veya ekipman uygunluğu üretmez.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
