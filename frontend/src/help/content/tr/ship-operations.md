---
key: ship-operations
title: Gemi operasyon kayıtları
roles: [Master, Crew / OOW, Chief Engineer]
permissions: [directory.read, operations.record.read, operations.record.write, operations.record.verify]
related: [operations-workspace, port-activity-sof, fuel-bunker-log, operational-downtime]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa seçili geminin liman olaylarını, yakıt kayıtlarını, açık duruşlarını ve incelemedeki risk değerlendirmelerini **zaman sırasıyla** gösterir. Her satırda kayda yazılan değerler görünür.

Bu sayfadaki **Gemi kayıtları** paneli gemi operasyon planları içerir. Her kayıt, gemi için tutulan bir şirket kaydıdır.

## Kim kullanır
- **Master ve Chief Officer:** liman olaylarını ve yük işlemlerini izlemek için.
- **Chief Engineer:** yakıt kayıtlarını görmek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.
- Gemi kayıtlarını okumak için `operations.record.read`, yazmak için `operations.record.write`, doğrulamak için `operations.record.verify` yetkisi gerekir.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kayıtlarını **Gemi** sütunuyla bir listede gösterir. Tek gemiye bakmak için listenin üstündeki **Gemi** alanından gemiyi seçin; gemi otomatik seçilmez. Aşağıdaki bölümler gemi seçilince listenin altında görünür.
2. **Liman olayları** ve **Yakıt kayıtları** bölümlerinde son kayıtlara bakın.
3. **Kesinleşmemiş liman kayıtları (SOF)** bölümünde tamamlanacak kayıtları bulun.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.
6. Kayıt yazmak için listenin üstünde kayıt türünü seçin, **Yeni** düğmesine basın, bir taslak yazın (her alan değeriyle bilinir, gerekçesiyle bilinmiyor olarak işaretlenir ya da cevapsız kalır), gönderin ve başka bir kişinin doğrulamasını bekleyin. Düzeltme yeni bir sürümdür; eski metin geçmişte okunabilir kalır.

## Durumlar ne anlama gelir
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.
- **Taslak / Gönderildi / İade edildi / Doğrulandı / Sonuçsuz / Geri çekme istendi / Geri çekildi / Vazgeçildi:** gemi kaydının durumudur. Bir kaydın herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu doğrulayamaz.
- **Toplam bilinmiyor:** bir miktar eksik veya itirazlıdır ya da birimler farklıdır. Bilinmeyen asla sıfır sayılmaz.

## Yapamazsınız / dikkat
- Yakıt miktarları beyan edilen değerlerdir; sayfa hesap veya uygunluk kontrolü yapmaz.
- Operasyon planı, iş öncesi toplantı ve izin kaydı üründe yoktur.
- **Gemi kayıtları** paneli dışında sayfa yalnız okur. Hiçbir şey yetki vermez.
- Elektronik kayıt defteri bir şirket kaydıdır. Şirket kabulü kendi belgesi olarak kaydetmedikçe ve başka bir kişi doğrulamadıkça sayfa "Bayrak Devleti kabulü kaydedilmedi" gösterir; sayfa hiçbir zaman Bayrak Devleti onayı iddia etmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
