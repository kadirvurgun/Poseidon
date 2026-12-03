---
key: master-dashboard
title: Kaptan panosu
roles: [Master]
permissions: [directory.read]
related: [departure-signoff, crew-eligibility, deck-daily-log, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Kaptan panosu iki soruyu ayırır: "Hangi kararlar kaydedildi?" ve "Hangi işler karar bekliyor?" Römorkör atama yanıtları, incelemedeki planlar, risk değerlendirmeleri, emniyet olayları ve sertifikalar burada görünür.

## Kim kullanır
- **Master:** kendi kararını bekleyen işleri bulmak ve önceki kararları gözden geçirmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa tek bir gemi için açılır. Gemi otomatik seçilmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Başka bir gemiye geçmek için **Başka gemi seç** düğmesine basın.
2. **Kayıtlı bilgi** etiketli bölümlerde kaydedilmiş kararlarınızı okuyun.
3. **Karar veya onay bekliyor** etiketli bölümlerde kaydın adına basıp kararı ilgili ekranda verin.
4. Emniyet olaylarını ve tarihi yaklaşan sertifikaları kontrol edin.
5. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Güncel geçerliliği burada denetlenmedi:** karar penceresi sürüyor olabilir, ancak koşullar değişmiş olabilir. Kaydı açıp kontrol edin.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Bu pano karar vermez ve karar önermez. Kalkış, römorkaj ve iş durdurma kararı Kaptana aittir.
- Görev devri için bağlı bir kaynak yoktur; devri geminizin prosedürüyle yapın.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
