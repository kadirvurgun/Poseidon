---
key: vessel-type-hub
title: Gemi tipleri
roles: [Shore Operations, Vessel Management, Technical Superintendent]
permissions: [directory.read]
related: [tanker-workspace, bulk-workspace, container-workspace, special-ship-profile]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Gemi tipleri sayfası her geminin **kayıtlı gemi tipini** ve o gemiyi listeleyen tip çalışma alanlarını gösterir. Tipi kayıtlı olmayan gemiler ayrı listelenir.

## Kim kullanır
- **Shore Operations / Vessel Management:** filodaki tipleri görmek için.
- **Technical Superintendent:** tipi eksik gemileri bulmak için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) gerekir.

## Adım adım
1. Sayfayı açın. Tek bir gemiye bakmak için **Gemi** alanından gemi seçin.
2. Bir geminin altındaki adları okuyun; bunlar gemiyi listeleyen çalışma alanlarıdır.
3. Tipi eksik gemide gemi adına basıp profilini açın ve tipi orada kaydedin.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Kaydedilmedi / Bilinmiyor:** gemi tipi girilmemiştir veya bilinmediği beyan edilmiştir.
- **Hiçbir tip çalışma alanı bu metni tanımıyor:** tip kayıtlıdır, ancak sözcükleri bir çalışma alanına uymaz.

## Yapamazsınız / dikkat
- Gemi tipi serbest metindir ve doğrulanmamıştır. Ürün tip tahmin etmez.
- Listelenmek bir kuralın gemiye uygulandığı anlamına gelmez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
