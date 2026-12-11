---
key: vessel-registry
title: Gemiler ve römorkörler
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [fleet, companies, tenant-configuration]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin gemilerini ve römorkörlerini tanımladığınız ana veri sayfasıdır. Ürünü kullanmaya başlarken filonuzu buradan eklersiniz; kullanımdan kalkan gemiyi silmeden pasife alırsınız.

## Kim kullanır
- **Kiracı yöneticisi / filo yöneticisi:** yeni gemi ve römorkör ekler, tanımı düzenler, pasife alır.
- **Diğer kullanıcılar:** listeyi görüntüler ve gemi bilgilerine bakar.

## Başlamadan önce
- Gemiyi bağlayacağınız şirket **Şirketler** sayfasında tanımlı olmalıdır.
- Yeni kayıt için kiracı genelinde dizin yönetim yetkisi gerekir; yetkiniz yoksa **Yeni** düğmesi görünmez.

## Adım adım
1. Liste tüm filoyu gösterir. Arama kutusu kod, ad ve IMO içinde arar; **Sütun filtreleri** ile tür ve durum seçebilir, sütun başlığına tıklayarak sıralayabilirsiniz.
2. **Yeni** ile kod, ad, tür (gemi/römorkör) ve şirket girip kaydedin.
3. Kayıt açıldığında **Gemi bilgilerini düzenle** bağlantısıyla IMO, bayrak, tip, klas ve tonaj bilgilerini mevzuat profiline kaynağıyla girin.
4. Satıra çift tıklayarak veya seçip **Görüntüle** ile kaydı açın; **Düzenle** ile kod ve adı değiştirin.
5. Kullanımdan kalkan gemiyi seçip **Pasife al** deyin ve gerekçe yazın. Gerekirse kayıt sayfasından **Aktifleştir** ile geri alın.
6. **Dışa aktar** listeyi CSV olarak indirir.

## Durumlar ne anlama gelir
- **Aktif:** gemi kullanımda.
- **Pasif:** gemi kullanımdan kalktı; kayıtları ve denetim izi korunur.
- **Gizli:** gemi bilgileri bir inşa dosyasına bağlı ve dosya okuma yetkiniz yok.
- **—:** bilgi henüz girilmedi veya bilinmiyor; "bilinmiyor" asla "yok" sayılmaz.

## Yapamazsınız / dikkat
- Gemi kaydı silinmez; yalnız pasife alınır.
- Tür (gemi/römorkör) kayıttan sonra değiştirilemez.

## Sorun olursa
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.
- **Bu işlem için yetkiniz yok:** kiracı yöneticinize başvurun.

## İlgili sayfalar
