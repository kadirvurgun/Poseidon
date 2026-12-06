---
key: environmental-records
title: MARPOL ve çevre kayıtları
roles: [Master, Chief Engineer, DPA / HSEQ]
permissions: [certificate.read, daily.engine.read, operations.fuel.read, hse.safety_event.read, operations.record.read, operations.record.write, operations.record.verify, env.book.acceptance.verify]
related: [environmental-ops, marpol-control, fuel-bunker-log, engine-daily-log, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir geminin çevre kayıtlarını toplar: MARPOL'ü anan sertifikalar, makine jurnallerindeki değerler, yakıt kayıtları ve tüm çevre olayları.

Bu sayfadaki **Gemi kayıtları** paneli petrol, kargo (NLS), çöp ve diğer çevre kayıt defterleri ile elektronik defter kabulü içerir. Her kayıt, gemi için tutulan bir şirket kaydıdır.

## Kim kullanır
- **Master ve Chief Engineer:** önceki bir çevre kaydını bulmak için.
- **DPA / HSEQ:** açık ve kapalı çevre olaylarını birlikte okumak için.

## Başlamadan önce
- Her liste kendi modülünün okuma yetkisini ister; örneğin `certificate.read`, `daily.engine.read` veya `hse.safety_event.read`.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.
- Gemi kayıtlarını okumak için `operations.record.read`, yazmak için `operations.record.write`, doğrulamak için `operations.record.verify` yetkisi gerekir.
- Elektronik defter kabulüne ilişkin şirket kaydı yalnız hiçbir rol paketinde bulunmayan `env.book.acceptance.verify` yetkisiyle ve değiştirebileceğiniz bir gemi için doğrulanır.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. MARPOL'ü anan sertifikalara bakın.
3. Makine jurnallerindeki çevre bilgilerini ve yakıt kayıtlarını okuyun.
4. **Açık ve kapalı çevre olayları** bölümünde aradığınız olayı bulun.
5. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.
6. **Gemi kayıtları** panelinde kayıt türünü seçin, bir taslak yazın (her alan değeriyle bilinir, gerekçesiyle bilinmiyor olarak işaretlenir ya da cevapsız kalır), gönderin ve başka bir kişinin doğrulamasını bekleyin. Düzeltme yeni bir sürümdür; eski metin geçmişte okunabilir kalır.

## Durumlar ne anlama gelir
- **Beyan edildi:** değeri bir kişi jurnale yazmıştır. Sistem ölçmemiştir.
- **Sertifika dosyası bağlanmamış:** kaydın belgesi yoktur. Eklemek için sertifika merkezini açın.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.
- **Taslak / Gönderildi / İade edildi / Doğrulandı / Sonuçsuz / Geri çekme istendi / Geri çekildi / Vazgeçildi:** gemi kaydının durumudur. Bir kaydın herhangi bir sürümünü yazan, değiştiren veya gönderen kişi onu doğrulayamaz.
- **Toplam bilinmiyor:** bir miktar eksik veya itirazlıdır ya da birimler farklıdır. Bilinmeyen asla sıfır sayılmaz.

## Yapamazsınız / dikkat
- Sayfa yağ kayıt defteri, çöp kayıt defteri veya başka bir kanuni kayıt defterinin yerine geçmez.
- Liste sertifikaları yalnız beyan edilen ad, tür ve dayanaktaki sözcüklerle bulur. Bu sözcükleri içermeyen sertifika, sertifika kaydı sayfasındadır.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez. Sayfa uyum hükmü vermez.
- **Gemi kayıtları** paneli dışında sayfa yalnız okur. Hiçbir şey yetki vermez.
- Elektronik kayıt defteri bir şirket kaydıdır. Şirket kabulü kendi belgesi olarak kaydetmedikçe ve başka bir kişi doğrulamadıkça sayfa "Bayrak Devleti kabulü kaydedilmedi" gösterir; sayfa hiçbir zaman Bayrak Devleti onayı iddia etmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
