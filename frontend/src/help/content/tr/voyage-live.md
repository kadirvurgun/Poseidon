---
key: voyage-live
title: Sefer merkezi
roles: [Master, Chief Officer, Shore Operations]
permissions: [directory.read]
related: [operations-workspace, noon-report, deck-daily-log, port-activity-sof]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Sefer merkezi seçili gemi için öğle raporu, güverte jurnali, liman olayı, kalkış kararı ve duruş kayıtlarını bir araya getirir. Konum, sürat, kalan mesafe ve ETA yalnız **kayda yazıldığı hâliyle** görünür.

## Kim kullanır
- **Master ve Chief Officer:** sefer kayıtlarını sırayla gözden geçirmek için.
- **Shore Operations:** geminin son bildirdiği bilgileri görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Gemi otomatik seçilmez.
2. **Öğle raporları** bölümünde en üstteki kaydın **Kayıt zamanı** değerine bakın.
3. Seyir değerlerini güverte jurnali kayıtlarıyla karşılaştırın.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Sayfa canlı konum göstermez ve varış zamanı hesaplamaz. Üründe AIS veya sensör bağlantısı yoktur.
- Sefer ve gemi konumu bölümleri bu nedenle "yapılandırılmadı" der.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
