---
key: system-lookups
title: Kod listeleri ve ek alanlar
roles: [Tenant Admin, DPA / HSEQ]
permissions: [config.read, config.draft, config.approve]
related: [tenant-configuration, management-of-change, permission-matrix]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin formlarda kullandığı seçim listelerini (kod listeleri) ve formlara kod yazmadan eklenen alanları (ek alanlar) yönetir. Bugün ek alan eklenebilen form, değişiklik yönetimi formudur.

## Kim kullanır
- **Kiracı yöneticisi:** listeleri ve ek alanları taslak olarak hazırlar.
- **Onay yetkisi olan başka bir kişi:** taslağı yayınlar.

## Başlamadan önce
- Görmek için `config.read`, taslak için `config.draft`, yayın için `config.approve` gerekir.
- Taslağı hazırlayan kişi aynı taslağı yayınlayamaz.

## Adım adım
1. **Kod listeleri** sekmesinde **Yeni** ile bir liste kodu girin veya mevcut bir listeyi açıp **Düzenle** düğmesine basın. Açılan satır önce salt okunur görünür.
2. Liste adını ve değerleri (kod, görünen ad, sıra, etkin) girip **Taslağı kaydet** düğmesine basın.
3. Başka bir yetkili kişi gerekçe yazıp **Yayınla** düğmesine basar; isterse yürürlük başlangıcı seçer.
4. **Ek alanlar** sekmesinde forma alan ekleyin: tür (metin, sayı, tarih, seçim, evet/hayır), zorunluluk, sıra ve seçim için liste.
5. Ek alanları da başka bir kişi yayınlar. Yayından sonra alanlar formda görünür.

## Durumlar ne anlama gelir
- **Yürürlükte:** formlarda bugün kullanılan sürüm.
- **İleri tarihte yürürlüğe girecek:** yayınlandı, başlangıç zamanı gelmedi; önceki sürüm geçerlidir.
- **Taslak var:** yayınlanmamış bir sonraki sürüm hazırlanıyor.
- **Kullanımda:** bu kod veya alan kayıtlarda kullanılıyor; yalnız pasif yapılabilir.
- **Ürün tanımları:** ürünle gelen listeler; burada değiştirilemez.

## Yapamazsınız / dikkat
- Kayıtlarda kullanılan bir kod silinemez, yalnız pasif yapılır; eski kayıtlar eski adla görünmeye devam eder.
- Listenin kendisi silinmez: kayıtlar kullandıkları sürüme bağlıdır. Yayınlanmamış taslak, gerekçe yazılarak geri çekilir.
- Yayınlanmış bir alanın kodu, türü ve listesi değişmez.
- Bu listeler şirket ayarıdır; mevzuat kataloğu veya uzman onayı değildir.

## Sorun olursa
- **Kendi hazırladığınız taslağı yayınlayamazsınız:** başka bir yetkili kişiden yayınlamasını isteyin.
- **Kullanılan liste yayınlanmamış:** önce listeyi yayınlayın, sonra ek alanları.
- **Bu kayıt siz düzenlerken değişti:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
