---
key: vdr
title: Seyir kayıtları (VDR)
roles: [Master, DPA, Chief Engineer, Technical Superintendent]
permissions: [vdr.profile.read, vdr.profile.edit, vdr.applicability.assess, vdr.task.open, vdr.task.report, vdr.task.verify, vdr.package.import, vdr.timeline.read, vdr.finding.draft, vdr.dashboard.read, vdr.exception.review, vdr.settings.draft, vdr.settings.approve]
related: [safety-events, confidential-reporting, action-plan]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Köprüüstündeki seyir veri kaydedicisinin (VDR veya S-VDR) cihaz profilini ve yıllık performans testini tutarsınız. Bir olaydan sonra kaydın korunmasını görev olarak izler, kayıt paketlerinin bütünlüğünü kaydeder, olay zaman çizelgesini kurar ve incelemeyi yaparsınız. Otomatik alım (faz 2) ve yapay zekâ özeti (faz 3) şirket ayarıdır; bir kişi önerip başka bir kişi onaylamadıkça kapalıdır.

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
- **Şirket ayarı** sekmesinde bir kişi değişikliği gerekçesiyle önerir (`vdr.settings.draft`), başka bir kişi onaylar veya reddeder (`vdr.settings.approve`). Öneren kişi kendi önerisini onaylayamaz. Otomatik alım için paylaşım onayı referansı zorunludur.
- **Otomatik alım** salt okunurdur: kayıt cihazına hiçbir şey yazılmaz. Gemideki dışa aktarım (POSEIDON türetilmiş CSV) olayın **Otomatik alım** sekmesinden gönderilir. Sistem özeti (SHA-256) yeniden hesaplar, dosyayı virüs taramasından geçirir ve aynı paketi aynı cihaz için yalnızca bir kez alır. Özet farklıysa veya tarama geçmezse alım karantinaya düşer. Ses ve referans kanalları hiçbir zaman alınmaz.
- Her alım **"otomatik alındı, incelenmedi"** olarak kalır ve zaman çizelgesinde böyle işaretlenir. Yükleyen dışında bir kişi **Alımlar** kuyruğundan veya olay sayfasından incelemeye kabul eder ya da gerekçeyle reddeder. Kabul doğrulama değildir; reddedilen alım zaman çizelgesinden çıkar. İnceleme raporu yalnız incelemeye kabul edilmiş alımlara atıf yapabilir.
- **YZ özeti** yalnız türetilmiş zaman çizelgesini ve kayıtları kullanır, satırlarına atıf yapar ve hiçbir durumu değiştirmez; hiçbir yerde saklanmaz. Ekranda her zaman "YZ taslağı — emniyet/kaza değerlendirmesi değildir, insan incelemesi gerekir" yazar. Uzunluk sınırında kesilen taslak **EKSİK** olarak gösterilir. Şirketin asistan onay anahtarı da açık olmalıdır.
- Ses, mürettebat adları, kaptan ve tanık ifadeleri modele gönderilmez. Diğer gözlem metni yalnız ayrı bir anahtarla ve adlar, telefon numaraları ve e-posta adresleri çıkarılarak gönderilir. İstek ve yanıt içeriği günlüklere yazılmaz.
- Bu fazlar kullanıcı onayıyla açıldı (23.12.2026); uzman doğrulaması bekliyor.

## Sorun olursa
- **Görev ayrılığı:** işlemi başka bir yetkili kişi yapmalıdır.
- **Bu olay için açık bir koruma görevi zaten var:** mevcut görevi tamamlayın.
- **Bu özet başka bir cihaza kayıtlı / özet uyuşmuyor:** paketin kaynağını gemide kontrol edin.
- **Kaydı başka biri değiştirdi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
