---
key: arrival-readiness
title: Varışa hazırlık
roles: [Master, Crew / OOW, Shore Operations]
permissions: [directory.read]
related: [operations-workspace, voyage-live, certificate-command-center, pms-command-center]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Varışa hazırlık sayfasında bir sefer için **varış değerlendirmesi** kaydedilir ve Kaptan kendi varış kararını yazar. Sayfa ayrıca varıştan önce bakılacak kayıtları toplar: son öğle raporları, sertifika istisnaları, geciken kritik bakım, açık arızalar, risk değerlendirmeleri, emniyet aksiyonları ve liman olayları.

## Kim kullanır
- **Master ve Chief Officer:** varış hazırlığı toplantısında açık kayıtları görmek için.
- **Shore Operations:** desteklenecek konuları görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.
- Değerlendirmeyi görmek için `operations.arrival.read` ve `operations.voyage.read`, kaydetmek için `operations.arrival.assess`, karar yazmak için `operations.arrival.decide` yetkisi gerekir.
- Karar için ayrıca bu geminin varışına **Kaptan** olarak atanmış olmanız gerekir. Kalkış ataması yeterli değildir.
- Sefer, sefer merkezinde **Planlandı** durumunda olmalıdır.

## Adım adım
1. Sayfayı açın ve listeden bir gemi seçin. Gemi otomatik seçilmez.
2. Seferin altında **Varışı şimdi değerlendir** düğmesine basın. Sunucu kaynak kayıtları okur ve açık konuları kaydeder.
3. **Açık konular** listesini okuyun. **Erişim gerekli** yazan konunun kaynağını okuma yetkiniz yoktur; yetkili bir kişiye sorun. Bilinmeyen konuları geminin kendi kontrol listesiyle takip edin.
4. Açık kayıtları sahibi olan ekranda kapatın ve yeniden değerlendirin.
5. Atanmış Kaptan gerekçe yazarak **Beklet** veya **Reddet** kaydedebilir.

## Durumlar ne anlama gelir
- **Engelli:** en az bir kaynakta bilinen bir uygunsuzluk var.
- **İnceleme gerekli:** bilinen bir engel yok, ancak açık konular var. Hazır demek değildir.
- **Güncel değil:** sefer değişti veya daha yeni bir değerlendirme var. Yeniden değerlendirin.
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.

## Yapamazsınız / dikkat
- Sayfa geminin varışa hazır olduğuna karar vermez. Değerlendirme hiçbir zaman "hazır" sonucu vermez.
- **Serbest bırakma kapalıdır:** uzman onaylı varış kontrol listesi ve varış kuralı yoktur.
- Gizli emniyet bildirimleri değerlendirmeye hiçbir zaman girmez. Liste bunu, böyle bir bildirim olsa da olmasa da her seferinde yazar.
- Kalkış onayı varış için kullanılamaz.
- Kaydedilen değerlendirme ve karar değiştirilemez veya silinemez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
