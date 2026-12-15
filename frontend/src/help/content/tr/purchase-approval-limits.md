---
key: purchase-approval-limits
title: Sipariş onay limitleri
roles: [Tenant Admin, Management]
permissions: [purchase.read, purchase.price.read, config.read, config.draft, config.approve]
related: [purchase-orders, supplier-master]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Her rolün hangi tutara kadar sipariş onaylayabileceğini tüm gemiler veya tek gemi için belirlersiniz. Limitler sürümlü bir şirket ayarıdır.

## Kim kullanır
- **Ayar taslağı yetkisi olan kişi:** limitleri yazar.
- **Ayar onay yetkisi olan başka bir kişi:** onaylar.

## Başlamadan önce
- İki yetki de şirket genelinde olmalıdır.
- Limitleri önce şirket içinde kararlaştırın. Sistem tutar önermez.

## Adım adım
1. **Yeni** ile başlık ve dayanak girin, örneğin şirket prosedürü.
2. Her rol, gemi ve para birimi için en yüksek tutarla bir satır ekleyin.
3. Sipariş üstü mal kabul edilebilecekse mal kabul toleransını yüzde olarak girin. Boşsa sipariş üstü kabul edilmez. Taslağı kaydedin.
4. Başka bir kişi kaydı açıp gerekçeyle onaylar. Önceki limitlerin yerini alır.
5. Artık geçerli olmaması gereken limitleri gerekçeyle geri çekin.

## Durumlar ne anlama gelir
- **Taslak:** henüz etkisi yoktur.
- **Onaylandı:** yürürlüktedir; siparişler buna göre denetlenir.
- **Yerine yenisi geldi, Geri çekildi:** kayıt olarak saklanır.

## Yapamazsınız / dikkat
- Limitleri yazan kişi onaylayamaz.
- Onaylı limit yoksa hiç kimse sipariş onaylayamaz.
- Tek gemi için yazılan limit, aynı rol ve para biriminin genel limitinin yerine geçer.
- Limit, bir talebin tüm siparişlerinin toplamıyla karşılaştırılır. Başka para birimindeki siparişler kaydedilmiş döviz kuruyla çevrilir; kur yoksa onay reddedilir.
- Örnek limitler onaylanamaz.

## Sorun olursa
- **Zaten bir taslak var:** önce o taslağı düzenleyin veya geri çekin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
