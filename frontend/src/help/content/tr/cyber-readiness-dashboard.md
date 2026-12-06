---
key: cyber-readiness-dashboard
title: Filo siber hazırlığı
roles: [DPA, Technical Superintendent, Tenant Admin]
permissions: [cyber.readiness.read]
related: [cyber-readiness, cyber-control, cyber-incident, dpa-dashboard]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, **görebildiğiniz her gemi** için siber kayıtların sonucunu, inceleme bekleyen kontrolleri, siber vakaları ve karadaki **şirketlerin sistemlerini** gösterir.

## Kim kullanır
- **DPA ve Technical Superintendent:** önce hangi gemilere bakmak gerektiğini görmek için.
- **Tenant Admin:** bu görev role verildiyse şirket sistemleri listesini tutmak için.

## Başlamadan önce
- `cyber.readiness.read` yetkisi gerekir. Şirket sistemleri için `cyber.asset.read` ve tüm kuruluşu okuma kapsamı; değiştirmek için ayrıca `cyber.asset.write` ve tüm kuruluşu yönetme kapsamı gerekir.
- Hiç kaydı olmayan gemi de listelenir.

## Adım adım
1. Sayfayı açın ve tüm gemilerde bırakın.
2. **Siber kayıtların sonucu** bölümünde önce **Karşılanmıyor** olan gemilere bakın, sonra diğerlerinin nedenlerini okuyun.
3. Bir geminin kendi hazırlık sayfasını görmek için gemiyi açın.
4. Karadaki bir sistemi eklemek için **Şirketlerin sistemleri** bölümünde **Yeni sistem** formunu açın. Şirketi seçin, kod ve ad yazıp **Kaydet** düğmesine basın.
5. Bir sistem artık kullanılmıyorsa açın, gerekçe yazın ve kullanımdan kaldırın. Geçmiş kalır.

## Durumlar ne anlama gelir
- **Karşılanıyor:** onaylı şirket listesinin her maddesi doğrulanmış ve güncel kayıtlarla karşılanmış.
- **Karşılanmıyor:** en az bir bilinen sorun kayıtlıdır.
- **Bilinmiyor:** kayıtlar eksik veya doğrulanmamıştır. Kaydı olmayan gemi her zaman bilinmiyor durumundadır.

## Yapamazsınız / dikkat
- Sayfa puan vermez, gemileri sıralamaz ve hiçbir şeyi serbest bırakmaz.
- Parola, anahtar veya ağ adresi yazmayın. Sunucu bunları reddeder.
- Şirket sistemleri bir geminin listesinde görünmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Şirket sistemleri görünmüyor:** tüm gemileri seçin ve yetkinizin tüm kuruluşu kapsadığını kontrol edin.

## İlgili sayfalar
