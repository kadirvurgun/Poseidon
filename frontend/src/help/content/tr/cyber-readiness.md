---
key: cyber-readiness
title: Siber hazırlık
roles: [DPA, Master, Technical Superintendent]
permissions: [cyber.readiness.read]
related: [cyber-control, cyber-incident, cyber-readiness-dashboard]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa **tek bir geminin** siber kayıtlarının neyi gösterdiğini ve neyin eksik olduğunu gösterir. Sonuç **Karşılanıyor**, **Karşılanmıyor** veya **Bilinmiyor** olur ve sayfa her okunduğunda yeniden hesaplanır.

## Kim kullanır
- **Master ve Technical Superintendent:** hangi kayıtların eksik olduğunu görmek için.
- **DPA:** gemiyle yapılacak takibi hazırlamak için.

## Başlamadan önce
- `cyber.readiness.read` yetkisi gerekir. Sonucun altındaki listeler kendi kayıtlarının okuma yetkisini ister.
- Okuyamadığınız kaynak bir neden olarak yazılır. Bu, sonucu yalnız daha belirsiz yapabilir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. **Siber kayıtların sonucu** bölümünde sonucu ve altındaki bütün nedenleri okuyun.
3. Bir neden üzerinde çalışmak için **Siber kontroller** veya **Siber vakalar** kaydını açın.
4. Sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Karşılanıyor:** şirket listesi onaylı; her zorunlu kontrol ve erişim gözden geçirmesi onaylanmış, uygulanmış, güncel ve kanıtı doğrulanmış; test gereken her sistemin hedefler içinde güncel bir geri yükleme testi var; bütün sistemler sınıflandırılmış ve açık vaka yok.
- **Karşılanmıyor:** incelenmiş bir kontrol uygulanmamış, bir kayıt emniyete gerçekleşmiş bir etki bildiriyor veya en yeni geri yükleme testi bir hedefi tutturamamış.
- **Bilinmiyor:** bir şey eksik, çok eski, incelenmemiş, doğrulanmamış veya sizin için görünür değil.

## Yapamazsınız / dikkat
- Sayfa yalnız okur. Puan veya yüzde vermez ve hiçbir gemiyi serbest bırakmaz. **Karşılanıyor** sonucu şirket listesine aittir; klas veya bayrak onayı değildir.
- Onaylı zorunlu kontrol listesi yoksa her gemi **Bilinmiyor** durumunda kalır. Liste **Şirket kuralları** sekmesinde girilir.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bir neden, okuyamadığınız bir kaynağı gösteriyor:** o yetkiye sahip bir kişiden bakmasını isteyin.
- **Liste onaylandıktan sonra bir sistemin önemi düşürüldü:** daha yeni bir liste onaylanana kadar sonuç **Bilinmiyor** kalır; böylece başarısız bir test, sistemin önemi düşürülerek kaybolmaz.
- **Bağlı kanıt güncel değil, doğrulanmamış veya size açık değil:** kontrol yalnızca açabildiğiniz güncel ve doğrulanmış kanıtla sayılır.

## İlgili sayfalar
