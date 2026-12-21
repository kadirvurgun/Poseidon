---
key: finance-settings
title: Finans ayarları
roles: [Tenant Admin, Management]
permissions: [finance.read, config.read, config.draft, config.approve]
related: [finance-invoices, finance-budgets, supplier-portal-links]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Ana para birimini, fatura eşleştirmesinin fiyat ve miktar toleranslarını ve bir tedarikçi portalı bağlantısının kaç gün geçerli kalacağını belirlersiniz. Ayarlar sürümlü bir şirket ayarıdır.

## Kim kullanır
- **Ayar taslağı yetkisi olan kişi:** bir sürüm yazar.
- **Ayar onay yetkisi olan başka bir kişi:** onu onaylar.

## Başlamadan önce
- Değerleri önce şirket içinde kararlaştırın. POSEIDON hiçbiri için varsayılan değer tutmaz ve öneri yapmaz.
- Her iki yetki de tüm şirket için gereklidir.

## Adım adım
1. **Yeni**yi seçin; bir başlık ve dayanak girin, örneğin şirket finans prosedürü.
2. Ana para birimini, yüzde olarak fiyat ve miktar toleransını ve gün olarak portal bağlantı süresini girin. Şirketiniz bir değere karar vermediyse boş bırakın. Taslağı kaydedin.
3. Başka bir kişi açar ve gerekçeyle onaylar. Önceki sürüm böylece yerini yenisine bırakır.
4. Artık geçerli olmaması gereken bir sürümü gerekçeyle geri çekin.

## Durumlar ne anlama gelir
- **Taslak:** henüz etkisi yoktur.
- **Onaylı:** yürürlüktedir.
- **Yerine yenisi geldi, Geri çekildi:** kayıt için saklanır.
- **Ayarlanmadı:** değer boştur. Boş hiçbir zaman sıfır demek değildir.

## Yapamazsınız / dikkat
- Bir sürümü yazan kişi onu onaylayamaz.
- Onaylı tolerans yoksa siparişinden farklı bir fatura **Bilinmiyor** görünür ve onaylanamaz.
- Onaylı ana para birimi yoksa toplamlar çevrilmez. Onaylı bağlantı süresi yoksa portal bağlantısı oluşturulamaz.
- Örnek ayarlar onaylanamaz.
- POSEIDON yasal bir muhasebe defteri değildir: bu ayarlar büyük defter, yevmiye kaydı veya vergi beyannamesi oluşturmaz.

## Sorun olursa
- **Zaten bir taslak var:** önce o taslağı düzenleyin veya geri çekin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
