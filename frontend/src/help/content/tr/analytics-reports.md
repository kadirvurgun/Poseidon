---
key: analytics-reports
title: Rapor kütüphanesi
roles: [Shore Operations, Technical Superintendent, DPA / HSEQ]
permissions: [directory.read]
related: [executive-dashboard, metric-catalog, certificate-command-center, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Rapor kütüphanesi, menüdeki **Raporlar** alanının ana sayfasıdır. Hazır raporların listesini, seçtiğiniz raporun tablosunu ve açabileceğiniz panoların listesini gösterir. Cevapladığı soru şudur: "Yetkim olan gemiler için bu kayıtların tam listesi nedir?" Filo envanteri, sertifika tarihleri ve açık emniyet aksiyonları raporları çalışır. Diğer hazır raporların veri kümesi henüz etkin değildir.

## Kim kullanır
- **Shore Operations / Technical Superintendent:** filo envanterini ve sertifika tarihlerini izlemek için.
- **DPA / HSEQ:** açık emniyet aksiyonlarını ve terminlerini izlemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) gerekir. Sertifika raporu ayrıca `certificate.read`, emniyet aksiyonları raporu `hse.safety_event.read` yetkisi ister. Yetkiniz olmayan rapor listede yer almaz.
- **CSV indir** düğmesi için ayrı bir dışa aktarma yetkisi (`reporting.run.export`) gerekir.

## Adım adım
1. **Standart raporlar** listesinde bir raporu seçip **Raporu aç** düğmesine basın veya satıra çift tıklayın. Sertifika raporu bugünden başlayan 30 günlük dönemle açılır. Listede arama, sütun başlığından sıralama ve **Veri kümesi** filtresi vardır; seçimleriniz adres çubuğunda kalır. **Dışa aktar** rapor listesini CSV olarak verir.
2. Gerekirse **Gemi**, **Başlangıç** ve **Bitiş** alanlarını seçip **Uygula** düğmesine basın.
3. Tablonun üstündeki uyarıları okuyun. Kaydı olmayan veya okunamayan gemiler orada yazar.
4. Bir satırın gemi koduna basın; kaynak kayıt veya kaynak liste açılır.
5. Uzun raporlarda **Önceki** ve **Sonraki** ile sayfa değiştirin.
6. Aynı satırları dosya olarak almak için **CSV indir** düğmesine basın. Dosya, sayfadaki filtrelerle tüm satırları içerir.

**Panolar:** **Panolar** görünümü, açma yetkiniz olan rol panolarını (Bugün altındaki rol görünümleri) ve filo analiz panolarını tek listede gösterir. **Menüdeki yeri** sütunu panonun menüde nerede durduğunu söyler. **Panoyu aç** veya çift tıklama panoyu açar. Liste yetki vermez veya kaldırmaz; yetkiniz olmayan pano listede yer almaz.

## Durumlar ne anlama gelir
- **Veri kümesi etkin değil:** bu rapor henüz hesaplanamaz. Boş sonuç değildir. Satır listede kalır, ancak **Raporu aç** pasif olur ve nedeni düğmenin üzerinde yazar.
- **Bilinmiyor:** alan kaydedilmemiş. Dosyada `UNKNOWN` yazar.
- **Erişim gerekli:** alan var, ancak okuma yetkiniz yok. Dosyada `ACCESS_REQUIRED` yazar.
- **İnceleme gerekli (tarih durumu):** sertifikanın tarihleri eksik veya çelişkili.
- **Kaydedilmedi (doğrulama):** sertifika için doğrulama kaydı yok. Doğrulanmış sayılmaz.
- **Gecikmiş:** aksiyonun termin tarihi (UTC takvimi) geçmiş ve aksiyon hâlâ açık.

## Yapamazsınız / dikkat
- Sayfa kayıt değiştirmez, rapor tasarlamaz ve rapor zamanlamaz.
- Geminin idari durumu sistemde kayıtlı olmadığı için envanterde Bilinmiyor görünür.
- Bitiş tarihi olmayan sertifikalar her dönemde listelenir; gözden kaçmamaları içindir.
- 10.000 satırı aşan rapor kısaltılmaz, reddedilir. Gemiyi veya dönemi daraltın.
- İndirilen dosya o anın kopyasıdır. Kişisel veri ve şirket bilgisi kurallarınıza uygun saklayın.

## Sorun olursa
- **Veriler okunamadı / Dosya oluşturulamadı:** bağlantıyı kontrol edip yeniden deneyin.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz satır yok:** dönem filtresini temizleyin ve tablonun üstündeki kapsam uyarılarını okuyun.

## İlgili sayfalar
