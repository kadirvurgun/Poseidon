---
key: arrival-readiness
title: Varışa hazırlık
roles: [Master, Crew / OOW, Shore Operations]
permissions: [directory.read, operations.voyage.read, operations.arrival.read, operations.arrival.assess, operations.arrival.decide]
related: [tenant-configuration, operations-workspace, voyage-live, certificate-command-center, pms-command-center]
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
- Şirketin, **Parametreler ve sistem tanımları** sayfasının **Şirket kuralları** sekmesinde onaylı bir **Varış kontrol listesi** olmalıdır. Liste yoksa Kaptan yalnız Beklet veya Reddet kaydedebilir.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin seferlerini son varış değerlendirmesi ve Kaptan kaydıyla listeler. Tek gemi için listenin üstündeki **Gemi** alanını kullanın; gemi otomatik seçilmez. Değerlendirme ve kararlar yalnız okunur; düzenlenmez ve silinmez.
2. Seferin satırını açın, **Varışı şimdi değerlendir** bölümünü açın ve şirket listesindeki her soruyu yanıtlayın. Bilmiyorsanız bilinmiyor seçin. Sunucu ayrıca kaynak kayıtları okur ve açık konuları kaydeder.
3. **Açık konular** listesini okuyun. **Erişim gerekli** yazan konunun kaynağını okuma yetkiniz yoktur; yetkili bir kişiye sorun.
4. Açık kayıtları sahibi olan ekranda kapatın ve yeniden değerlendirin.
5. Atanmış Kaptan gerekçe yazarak **Beklet** veya **Reddet** kaydedebilir.
6. Serbest bırakma mümkünse ayrı bir **Serbest bırak** formu açılır. Kaptan gerekçe yazar ve listenin kabul edilmesine izin verdiği her açık konu için bir önlem girer.

## Durumlar ne anlama gelir
- **Engelli:** en az bir kaynakta bilinen bir uygunsuzluk var.
- **İnceleme gerekli:** bilinen bir engel yok, ancak açık konular var. Hazır demek değildir.
- **Hazır:** şirket listesindeki ve kaynaklardaki her konunun sonucu olumludur. Serbest bırakma değildir.
- **Güncel değil:** sefer değişti veya daha yeni bir değerlendirme var. Yeniden değerlendirin.
- **Bu listede açık kayıt yok:** kaynak okundu ve açık kayıt bulunmadı. Yapılacak iş olmadığını kanıtlamaz.
- **Bu modülde henüz kayıt yok:** durum bilinmiyor; sıfır değildir.

## Yapamazsınız / dikkat
- Sayfa kendiliğinden serbest bırakmaz. Bu, atanmış Kaptanın kararıdır; değerlendirmeyi kaydeden kişi bu kararı veremez.
- Bilinen bir uygunsuzluk serbest bırakmayı her zaman engeller. Bilinmeyen bir konu için önlem yazılır; yazılamıyorsa serbest bırakma kapalı kalır.
- Listeyi şirket tanımlar. Bu bir uzman onayı değildir ve limanın izninin yerine geçmez.
- Süresi dolunca, sefer değişince veya daha yeni bir değerlendirme kaydedilince serbest bırakma geçerliliğini yitirir. Serbest bırakma anında kaynaklar yeniden okunur. Değerlendirmeden sonra yeni bir açık nokta çıktıysa yeniden değerlendirin.
- Gizli emniyet bildirimleri değerlendirmeye hiçbir zaman girmez. Liste bunu, böyle bir bildirim olsa da olmasa da her seferinde yazar.
- Kalkış onayı varış için kullanılamaz.
- Kaydedilen değerlendirme ve karar değiştirilemez veya silinemez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
