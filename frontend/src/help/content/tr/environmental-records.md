---
key: environmental-records
title: MARPOL ve çevre kayıtları
roles: [Master, Chief Engineer, DPA / HSEQ]
permissions: [certificate.read, daily.engine.read, operations.fuel.read, hse.safety_event.read]
related: [environmental-ops, marpol-control, fuel-bunker-log, engine-daily-log, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir geminin çevre kayıtlarını toplar: MARPOL'ü anan sertifikalar, makine jurnallerindeki değerler, yakıt kayıtları ve tüm çevre olayları.

## Kim kullanır
- **Master ve Chief Engineer:** önceki bir çevre kaydını bulmak için.
- **DPA / HSEQ:** açık ve kapalı çevre olaylarını birlikte okumak için.

## Başlamadan önce
- Her liste kendi modülünün okuma yetkisini ister; örneğin `certificate.read`, `daily.engine.read` veya `hse.safety_event.read`.
- Sayfa yalnız, sahibi olan modülde zaten okuyabildiğiniz kayıtları gösterir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. MARPOL'ü anan sertifikalara bakın.
3. Makine jurnallerindeki çevre bilgilerini ve yakıt kayıtlarını okuyun.
4. **Açık ve kapalı çevre olayları** bölümünde aradığınız olayı bulun.
5. Bir kaydın adına basıp sahibi olan ekranı açın; işi orada yapın.

## Durumlar ne anlama gelir
- **Beyan edildi:** değeri bir kişi jurnale yazmıştır. Sistem ölçmemiştir.
- **Sertifika dosyası bağlanmamış:** kaydın belgesi yoktur. Eklemek için sertifika merkezini açın.
- **Bu bilginin kaynağı yapılandırılmadı:** üründe bu bilgi için kayıt yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Sayfa yağ kayıt defteri, çöp kayıt defteri veya başka bir kanuni kayıt defterinin yerine geçmez.
- Liste sertifikaları yalnız beyan edilen ad, tür ve dayanaktaki sözcüklerle bulur. Bu sözcükleri içermeyen sertifika, sertifika kaydı sayfasındadır.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez. Sayfa uyum hükmü vermez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Beklediğiniz kayıt listede yok:** her liste en çok 25 kayıt gösterir. Kaydı sahibi olan ekranda arayın.

## İlgili sayfalar
