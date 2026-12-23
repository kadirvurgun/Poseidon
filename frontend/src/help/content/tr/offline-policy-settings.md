---
key: offline-policy-settings
title: Çevrimdışı politikalar
roles: [Tenant Admin]
permissions: [sync.policy.read, sync.policy.draft, sync.policy.approve]
related: [offline-conflict-center, system-health]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Çevrimdışı politikalar sayfası, hangi modülün bağlantı yokken çalışabileceğini müşteri ayarı olarak yönetir: modül açık veya kapalı, kira süresi, kota ve alan sınıflandırma referansı. Operatör yapılandırması üst sınırdır. Müşteri ayarı bir modülü kapatabilir, süreyi kısaltabilir veya kotayı düşürebilir; hiçbir şeyi genişletemez. Cevapladığı soru: "Hangi çevrimdışı modüller şu an açık ve hangi sınırlarla?"

## Kim kullanır
- **Kiracı yöneticisi:** çevrimdışı modülleri gözden geçirmek ve değişiklik önermek için (öneri yetkisi).
- **İkinci onaycı:** başka bir kişinin önerisini onaylamak veya reddetmek için (onay yetkisi).

## Başlamadan önce
- Sayfayı görmek için çevrimdışı politika okuma yetkisi gerekir. Öneri ve onay ayrı yetkilerdir ve rollere müşteri tarafından verilir.
- Açtığınız her modül için şirketinizin alan sınıflandırma belgesine bir referans hazırlayın.

## Adım adım
1. Tabloda her modülün operatör üst sınırını, onaylı müşteri ayarını ve şu an geçerli değeri okuyun.
2. **Değişiklik öner** düğmesine basın. Her modül için açık veya kapalı seçin; isterseniz kira süresini (saniye) ve kotayı girin. İş emri modülünde çevrimdışı tamamlama taleplerinin işaretini kaldırarak bunları engelleyebilirsiniz.
3. Açık her modüle alan sınıflandırma referansını yazın (bilgi amaçlıdır: ayarla birlikte kaydedilir, operatörün alan sınıflandırmasını değiştirmez), değişiklik gerekçesini girin ve **Öneriyi gönder** düğmesine basın.
4. Başka bir yetkili kişi sayfada bekleyen öneriyi ve onaylı ayara göre değişiklikleri görür, karar gerekçesini yazar ve **Onayla** veya **Reddet** düğmesine basar.
5. Öneriyi yapan kişi, karar verilmeden önce **Geri çek** ile öneriyi kaldırabilir.

## Durumlar ne anlama gelir
- **Öneri:** henüz karar verilmedi; hiçbir modülü açmaz veya değiştirmez.
- **Onaylı:** şu an geçerli müşteri ayarı. Etkin değer, operatör değeri ile bu ayarın en kısıtlayıcısıdır.
- **Yerini aldı, Reddedildi, Geri çekildi:** geçmiş kayıtlar; hiçbir etkisi yoktur.
- **Çevrimdışı açık (doğrulanmamış):** modül yapılandırılmıştır; bu, verinin doğrulandığı veya cihazın hazır olduğu anlamına gelmez.
- **Onaylı ayar yok:** operatör yapılandırması olduğu gibi geçerlidir.

## Yapamazsınız / dikkat
- Kendi önerinizi onaylayamaz veya reddedemezsiniz; onay için başka bir yetkili kişi gerekir.
- Kira süresi 86400 saniyeyi (24 saat) aşamaz ve operatör değerinden uzun olamaz.
- Onaylanan bir değişiklik yalnızca geçerli değerleri değişen modüllerde yeniden çevrimdışı kayıt gerektirir. Cihaz "çevrimdışı politika değişti" der ve kaydı yenilemenizi ister; cihazdaki veri silinmez.
- Sertifika sorgu kopyasını veya doküman rafını kapatmak yeni kopyaları durdurur; cihazdaki mevcut kopya kendi süresi dolana kadar okunabilir kalır.
- Onaylamak veya reddetmek onay yetkisi, geri çekmek öneri yetkisi gerektirir.
- Bu sayfa çevrimdışı yakalanan kayıtları onaylamaz veya doğrulamaz.

## Sorun olursa
- **Çevrimdışı politikalar okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bekleyen bir öneri var:** önce o öneri onaylanmalı, reddedilmeli veya geri çekilmelidir.
- **Öneri veya onaylı ayar değişti:** sayfayı yenileyip kararı yeniden verin.

## İlgili sayfalar
