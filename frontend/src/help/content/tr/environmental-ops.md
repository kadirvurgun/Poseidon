---
key: environmental-ops
title: Çevre operasyonları
roles: [Master, Chief Engineer, DPA / HSEQ]
permissions: [directory.read, operations.record.read, operations.record.write, operations.record.verify, env.book.acceptance.verify]
related: [operations-workspace, engine-daily-log, fuel-bunker-log, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Çevre operasyonları sayfası makine jurnalindeki sintine, slaç ve çevre kontrolü bilgilerini, güverte jurnalindeki balast faaliyetini, yakıt kayıtlarını ve açık çevre olaylarını gösterir.

Bu sayfadaki **Gemi kayıtları** paneli petrol, kargo (NLS), çöp ve diğer çevre kayıt defterleri ile elektronik defter kabulü içerir. Her kayıt, gemi için tutulan bir şirket kaydıdır.

## Kim kullanır
- **Chief Engineer:** jurnallerde yazan çevre bilgilerini gözden geçirmek için.
- **Master ve DPA / HSEQ:** açık çevre olaylarını izlemek için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve bu sayfadaki en az bir temel listenin modül okuma yetkisi gerekir. Yetkiniz olmayan listeler sayfada yer almaz.
- Sayfa yalnız gemileri kapsar; römorkörler listelenmez.
- Gemi kayıtlarını okumak için `operations.record.read`, yazmak için `operations.record.write`, doğrulamak için `operations.record.verify` yetkisi gerekir.
- Elektronik defter kabulüne ilişkin şirket kaydı yalnız hiçbir rol paketinde bulunmayan `env.book.acceptance.verify` yetkisiyle ve değiştirebileceğiniz bir gemi için doğrulanır.

## Adım adım
1. Sayfa, görebildiğiniz tüm gemilerin kayıtlarını **Gemi** sütunuyla bir listede gösterir. Tek gemiye bakmak için listenin üstündeki **Gemi** alanından gemiyi seçin; gemi otomatik seçilmez. Aşağıdaki bölümler gemi seçilince listenin altında görünür.
2. Makine jurnali bölümünde **inceleme gerekli** veya **dikkat** beyan edilen kayıtları bulun.
3. Açık çevre olaylarını emniyet olayları ekranında takip edin.
4. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
5. Sayfaya dönüp **Yenile** düğmesine basın.
6. Kayıt yazmak için listenin üstünde kayıt türünü seçin, **Yeni** düğmesine basın, bir taslak yazın (her alan değeriyle bilinir, gerekçesiyle bilinmiyor olarak işaretlenir ya da cevapsız kalır), gönderin ve başka bir kişinin doğrulamasını bekleyin. Düzeltme yeni bir sürümdür; eski metin geçmişte okunabilir kalır.

## Durumlar ne anlama gelir
- **Beyan edildi:** değer bir jurnal veya kayda yazılmıştır; doğrulanmamıştır.
- **Bu bilgiyi içeren kayıt yok:** jurnaller okundu, ancak bu alanlar doldurulmamış.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.
- **Taslak / Gönderildi / İade edildi / Doğrulandı / Sonuçsuz / Geri çekme istendi / Geri çekildi / Vazgeçildi:** gemi kaydının durumudur. Bir kaydın herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu doğrulayamaz.
- **Toplam bilinmiyor:** bir miktar eksik veya itirazlıdır ya da birimler farklıdır. Bilinmeyen asla sıfır sayılmaz.

## Yapamazsınız / dikkat
- Sayfa yağ kayıt defteri, çöp kayıt defteri veya balast kayıt defterinin yerine geçmez.
- Deşarj izni, özel alan kontrolü veya limit hesabı yapılmaz.
- **Gemi kayıtları** paneli dışında sayfa yalnız okur. Hiçbir şey yetki vermez.
- Elektronik kayıt defteri bir şirket kaydıdır. Şirket kabulü kendi belgesi olarak kaydetmedikçe ve başka bir kişi doğrulamadıkça sayfa "Bayrak Devleti kabulü kaydedilmedi" gösterir; sayfa hiçbir zaman Bayrak Devleti onayı iddia etmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
