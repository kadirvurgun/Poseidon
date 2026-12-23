---
key: integration-events
title: Veri alışverişi kayıtları
roles: [Tenant Admin, Support / Engineering, Regulatory / Assurance]
permissions: [import.read, assurance.inspection.read, audit.read, integration.run.read]
related: [integration-hub, connector-catalog, system-health]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, ürünün gelen ve giden veriyle ilgili kaydettiklerini listeler: içe aktarma dosyaları, mutabakat raporları, denetim içe aktarmaları, çevrimdışı değişiklikler, davet e-postaları ve bağlantı çalışmaları.

**Bağlantı çalışmaları** listesi, onaylı bir bağlantının her çalışmasını durumu, hata nedeni ve deneme sayısıyla gösterir.

## Kim kullanır
- **Tenant Admin ve Support / Engineering:** tamamlanmayan dosyayı veya iletiyi bulmak için.
- **Regulatory / Assurance:** denetim içe aktarmalarının ve mutabakat raporlarının durumunu görmek için.

## Başlamadan önce
- Sahibi olan modüllerden en az birinin okuma yetkisi gerekir. Bağlantı çalışmaları için `integration.run.read` izni ve şirketin bütün gemilerine erişim gerekir.
- Her liste yalnız o modülde okuyabildiğiniz kayıtları gösterir.

## Adım adım
1. Sayfayı açın. Bir gemi seçin veya tüm gemilerde bırakın.
2. Gereken listeyi açın, örneğin **Mutabakat raporları**.
3. Kaydın durumunu ve zamanlarını okuyun.
4. Kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Listeleri yeniden okumak için **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Denetlendi, içe aktarılmadı:** dosya okundu ve denetlendi. Kimse içe aktarmadı.
- **İçe aktarıldı:** satırları sahibi olan modül kaydetti.
- **Çakışma var, karar gerekiyor:** sunucu çevrimdışı değişikliğinizi uygulamadı. Kararı çakışma ekranında verin.
- **E-posta sunucusu iletiyi kabul etti:** iletiyi posta sunucusu aldı. Bir kişinin okuduğunu kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.

## Yapamazsınız / dikkat
- Bu sayfadan hiçbir şey gönderilemez, yinelenemez ve silinemez. Bir çalışmayı yinelemek için onu açın.
- **Bu oturumdaki içe aktarma dosyalarınız** listesi, yalnız oturum açtığınızdan beri kendi yüklediğiniz dosyaları gösterir. Başkalarının dosyaları görünmez.
- **Çevrimdışı değişikliklerinize verilen yanıtlar** yalnız sizin değişikliklerinizi gösterir. Çevrimdışı emniyet raporları bu listede yoktur.
- Boş liste, başka bir sistemin hiçbir şey göndermediğini kanıtlamaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
