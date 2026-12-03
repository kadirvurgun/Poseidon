---
key: vessel-dashboard
title: Gemi genel bakış
roles: [Master, Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [fleet-dashboard, pms-command-center, certificate-command-center, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Gemi genel bakış bir geminin operasyon, teknik ve güvence kayıtlarını **ayrı bölümlerde** gösterir. Üstte kayıtlı şirket ve IMO bilgisi yer alır. Tek bir "gemi durumu" hesaplanmaz; her bölüm kendi kaynağını anlatır.

## Kim kullanır
- **Master:** gemisinin açık kayıtlarını bir arada görmek için.
- **Shore Operations / Technical Superintendent:** bir gemiyi ziyaret veya görüşme öncesi incelemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa tek bir gemi için açılır. Gemi otomatik seçilmez.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Başka bir gemiye geçmek için **Başka gemi seç** düğmesine basın.
2. Üstteki **Şirket** ve **IMO** bilgisini kontrol edin.
3. Göstergelerde **Kaynak listesini aç** düğmesiyle ilgili listeye gidin.
4. Bölümlerde bir kaydın adına basıp sahibi olan ekranı açın.
5. İşi bitirince sayfaya dönüp **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.
- **Kaynak okunamadı:** liste şu anda gösterilemiyor. Yanındaki kod nedeni belirtir.
- **Kaydedilmedi:** bilgi bu gemi için girilmemiştir.
- **Erişim gerekli:** bilgi vardır veya olabilir, ancak rolünüz göremez.

## Yapamazsınız / dikkat
- Sayfa hiçbir kaydı değiştirmez ve yetki vermez. Listeler hazırlık, emniyet veya göreve uygunluk kararı değildir.
- Bir bölümün boş olması diğer bölümlerin de sorunsuz olduğunu göstermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
