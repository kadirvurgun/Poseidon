---
key: voyage-live
title: Sefer merkezi
roles: [Master, Crew / OOW, Shore Operations]
permissions: [directory.read, operations.voyage.read, operations.voyage.write, operations.voyage.close]
related: [tenant-configuration, operations-workspace, noon-report, deck-daily-log, port-activity-sof]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Sefer merkezinde seçili geminin **sefer kaydı** elle tutulur: limanlar, planlanan ve gerçekleşen saatler ve durum. Sayfa ayrıca öğle raporu, güverte jurnali, liman olayı, kalkış kararı ve duruş kayıtlarını bir araya getirir. Konum, sürat, kalan mesafe ve ETA yalnız **kayda yazıldığı hâliyle** görünür.

## Kim kullanır
- **Master ve Chief Officer:** sefer kayıtlarını sırayla gözden geçirmek için.
- **Shore Operations:** geminin son bildirdiği bilgileri görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.
- Sefer kaydını görmek için `operations.voyage.read`, yazmak için `operations.voyage.write` yetkisi gerekir. Yazmak için gemi düzenleme kapsamınızda olmalıdır.
- Seferi kapatmak için `operations.voyage.close` yetkisi gerekir. Şirketin, **Parametreler ve sistem tanımları** sayfasının **Şirket kuralları** sekmesinde onaylı bir **Sefer kapatma kuralı** olmalıdır.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kayıtlarını **Gemi** sütunuyla bir listede gösterir. Tek gemiye bakmak için listenin üstündeki **Gemi** alanından gemiyi seçin; gemi otomatik seçilmez. Bir satırı açmak veya **Görüntüle** kaydı okunur hâlde açar; **Düzenle** ve **Kaydı iptal et** yalnız izin verilen kayıtlarda görünür.
2. **Yeni** düğmesine basın, sorulursa gemiyi seçin; sefer numarasını, limanları ve planlanan saatleri yazıp **Kaydet** düğmesine basın. Saatler UTC'dir. **Liman uğrakları** bölümünde **Liman uğrağı ekle** düğmesine basın: sıra numarası, onaylı **Liman listesi** içinden liman, terminal ve planlanan saatler. Liman faaliyeti kayıtları bu uğrakları seçer.
3. Eksik alan kalmayınca **Planlandı olarak işaretle** düğmesine basın.
4. Gemi kalkınca **Gerçekleşen kalkışı kaydet**, varınca **Gerçekleşen varışı kaydet** bölümünü kullanın. Kayıtlı bir saati değiştirmek için gerekçe yazın.
5. Plan değişirse **Yeni taslak aç** düğmesini kullanın. Başlamamış bir sefer iptal edilebilir.
6. Varıştan sonra, bu sefer kaydını hiç yazmamış bir kişi **Seferi kapat** bölümünü açar, şirket kuralındaki soruları yanıtlar ve gerekçe yazar.
7. Bir gemi seçiliyken listenin altında öğle raporu ve güverte jurnali değerlerini okuyun; **Kayıt zamanı** değerine bakın.

## Durumlar ne anlama gelir
- **Planlandı:** plan tamamlandı. Kalkış onayı değildir.
- **Kalkış kaydedildi, varış yok:** bir kişi kalkış saatini yazdı; varış saati yok.
- **Kapatıldı:** bir kişi seferi kapattı. **Kapatmalar** bölümü yanıtları ve kuralın sürümünü gösterir.
- **İptal edildi veya kapatıldı, ancak kayıtlı bir saat uymuyor:** kayıt çelişkilidir; kontrol edin. Kapatıldıktan sonra saati düzeltilen sefer yeniden kapatılabilir.
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Sayfa canlı konum göstermez ve varış zamanı hesaplamaz. Üründe AIS veya sensör bağlantısı yoktur.
- Gemi konumu bölümü bu nedenle "yapılandırılmadı" der. Sefer durumu yalnız elle yazılan saatlerden gelir.
- Plan kalkışı onaylamaz; gerçekleşen saat de onay alındığını kanıtlamaz.
- Liman uğrağı silinmez. Gerekçe yazıp geri çekin; geçmişi kalır. Planlanan uğrak liman onayı ve varış değildir.
- Onaylı kapatma kuralı yoksa sefer açık kalır. Yanıtı bilinmiyor veya hayır olan zorunlu bir soru da seferi açık tutar.
- Kapatılan sefer yeniden açılamaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
