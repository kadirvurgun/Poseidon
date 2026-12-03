---
key: chief-officer-dashboard
title: Birinci zabit panosu
roles: [Chief Officer, Master]
permissions: [directory.read]
related: [deck-daily-log, risk-assessment, certificate-command-center, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Birinci zabit panosu seçili geminin güverte işlerini gösterir: incelenmemiş güverte jurnalleri, kesinleşmemiş liman kayıtları, incelemedeki risk değerlendirmeleri, emniyet aksiyonları ve sertifikalar.

## Kim kullanır
- **Chief Officer:** güverte kayıtlarını ve iş güvenliği hazırlığını takip etmek için.
- **Master:** güverte bölümünün bekleyen işlerini görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa tek bir gemi için açılır. Gemi otomatik seçilmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Başka bir gemiye geçmek için **Başka gemi seç** düğmesine basın.
2. **İnceleme kaydı olmayan güverte jurnalleri** bölümünde jurnali açıp kontrol edin.
3. **Kesinleşmemiş liman kayıtları (SOF)** bölümünde eksik saatleri tamamlayın.
4. Risk değerlendirmelerini ve termini geçen aksiyonları inceleyin.
5. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **İnceleme kaydı yok:** jurnal yazıldı, ancak inceleme kaydedilmedi. Jurnalin hatalı olduğu anlamına gelmez.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Onaylı bir risk değerlendirmesi tek başına işe başlama izni değildir. İzinler kendi sürecinde verilir.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
