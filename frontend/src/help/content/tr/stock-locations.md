---
key: stock-locations
title: Stok yerleri
roles: [Tenant Admin, Purchasing, Chief Engineer]
permissions: [stock.read, stock.write]
related: [stock-ledger, inventory-stock]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Malzemenin nerede durduğunu tanımlarsınız: her gemideki depolar ve karadaki ambarlar. Bir yer başka bir yerin içinde olabilir.

## Kim kullanır
- **Stok yetkisi olan gemi personeli:** kendi gemisinin yerlerini tutar.
- **Stok yetkisi olan ofis personeli:** karadaki yerleri tutar.

## Başlamadan önce
- Yer değiştirmek için o gemide stok kayıt yetkisi gerekir; kara yerleri için yetki şirket genelinde olmalıdır.

## Adım adım
1. Liste tüm gemileri ve görme yetkiniz varsa kara depolarını gösterir; gemiye göre süzün.
2. **Yeni** ile gemiyi veya **Kara** seçeneğini seçin, sonra kod ve ad girin.
3. Başka bir yerin içindeyse o yeri seçin.
4. Düzenlemek veya gerekçeyle pasife almak için satırı açın.

## Durumlar ne anlama gelir
- **Aktif:** burada giriş, çıkış ve sayım yapılabilir.
- **Pasif:** yeni hareket kaydedilemez.

## Yapamazsınız / dikkat
- İçinde stok veya aktif alt yer bulunan bir yer pasife alınamaz.
- Bir yer kendi gemisinde kalır; başka gemiye taşınamaz.

## Sorun olursa
- **Yerde hâlâ stok var:** önce malzemeyi aktarın veya sayımı düzeltin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
