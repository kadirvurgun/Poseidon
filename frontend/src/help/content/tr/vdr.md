---
key: vdr
title: Seyir kayıtları (VDR)
roles: [Master, DPA, Chief Engineer, Technical Superintendent]
permissions: [vdr.profile.read, vdr.profile.edit, vdr.applicability.assess, vdr.task.open, vdr.task.report, vdr.task.verify, vdr.package.import, vdr.timeline.read, vdr.finding.draft, vdr.dashboard.read, vdr.exception.review]
related: [safety-events, confidential-reporting, action-plan]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Köprüüstündeki seyir veri kaydedicisinin (VDR veya S-VDR) cihaz profilini ve yıllık performans testini tutarsınız. Bir olaydan sonra kaydın korunmasını görev olarak izler, kayıt paketlerinin bütünlüğünü kaydeder, olay zaman çizelgesini kurar ve incelemeyi yaparsınız. Bu faz 1'dir: otomatik okuma (faz 2) ve yapay zekâ özeti (faz 3) kapalıdır.

## Kim kullanır
- **Kaptan / vardiya zabiti:** koruma görevini açar, kaydın korunduğunu yöntem ve kanıtla bildirir.
- **Bağımsız doğrulayıcı:** bildirimi doğrular veya iade eder. Bu yetki kişiye ayrıca verilir.
- **DPA / emniyet ekibi:** panoyu izler, korunamayan kayıtların istisnasını inceler, paketleri kaydeder, zaman çizelgesi ve inceleme hazırlar.
- **Başmühendis / teknik müdür:** cihaz profilini ve testleri günceller.

## Başlamadan önce
- Her işlem kendi yetkisini ister. Listede yalnız görme yetkiniz olan olaylar görünür; gizli bildirimleri yalnız yetkili ekip görür.
- POSEIDON cihaza komut göndermez ve ham kayıt paketini almaz. Paket gemide kalır; burada yalnız SHA-256 özeti, boyutu ve gemideki yeri tutulur. Ses kayıtları gemiden çıkmaz.

## Adım adım
1. **Filo cihazları** sekmesinde bir gemiyi açın. Cihaz durumunu (VDR, S-VDR, cihaz yok, bilinmiyor) ve kanalları beyan edin. "Cihaz yok" veya "bilinmiyor" için gerekçe ve kaynak tarihi girin.
2. Uygulanabilirliği cihazı tanımlamayan yetkili bir kişi kaydeder. Muafiyet bir belge numarası ister.
3. Yıllık test için görev açın, sonucu kaydedin. Sertifika no ve kanıt birlikte girilir.
4. **Olay dosyaları** sekmesinde olayı açın. **Koruma görevi** sekmesinde görevi açın; korunduğunu saat dilimli zaman, yöntem ve kanıtla bildirin.
5. **Kayıt paketleri** sekmesinde paketin özetini, boyutunu, içerik sınıfını, tarama sonucunu ve gemideki yerini kaydedin. Tarama veya sınıf o an bilinmiyorsa sonra **Kontrol sonucunu kaydet** ile bir kez girin.
6. **Zaman çizelgesi** sekmesinde aralığı seçin. Römorkör kaydı eklemek için önce römorkör işini olaya bağlayın.
7. **İnceleme** sekmesinde gözlemleri, sınırlamaları ve boşlukları yazın ve onaya gönderin. Onayı başka bir kişi verir.

## Durumlar ne anlama gelir
- **Değerlendirmede / Koruma teyidi bekleniyor / Teyit bildirildi / Teyit doğrulandı:** koruma görevinin adımları.
- **Korunamadı:** kayıt korunamadı; DPA incelemesinden sonra da böyle kalır, başarı sayılmaz.
- **Cihaz bilinmiyor:** cihaz beyan edilmemiş; test "uygulanmaz" sayılmaz.
- **Karantinada:** özet uyuşmadı veya tarama başarısız; paket kullanılamaz.
- **Sertifika yok / Beyan edildi:** POSEIDON sertifikayı hiçbir zaman "geçerli" saymaz.

## Yapamazsınız / dikkat
- Kendi bildiriminizi doğrulayamaz veya iade edemezsiniz; kendi incelemenizi onaylayamazsınız.
- Ses ve görüntü kanalları (radar, ECDIS) kopyaya alınmaz.
- Değerler uydurulmaz: sıfır sıfırdır, eksik boş kalır. Saat dilimi olmayan zaman UTC çizgisine konmaz.
- İş özetine zaman girilmez.

## Sorun olursa
- **Görev ayrılığı:** işlemi başka bir yetkili kişi yapmalıdır.
- **Bu olay için açık bir koruma görevi zaten var:** mevcut görevi tamamlayın.
- **Bu özet başka bir cihaza kayıtlı / özet uyuşmuyor:** paketin kaynağını gemide kontrol edin.
- **Kaydı başka biri değiştirdi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
