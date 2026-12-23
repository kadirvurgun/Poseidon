---
key: regulatory-schema
title: Ortak mevzuat şeması
roles: [Regulatory / Assurance, DPA / HSEQ, Tenant Admin]
permissions: [regulatory.draft.read]
related: [requirement-master, regulatory-library, requirements]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Ortak şema, mevzuat izinin 21 alanını ve her alanın hangi kayıttan okunduğunu gösterir. Gereksinim alanları için doluluk sayıları da vardır.

## Kim kullanır
- **Regulatory / Assurance:** gereksinim, kaynak ve kontrol kayıtlarındaki eksikleri bulmak için.
- **DPA / HSEQ:** geminin gereksinim ve kontrol izini gözden geçirmek için.
- **Tenant Admin:** ortak alanların sahibini ve doluluğunu görmek için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) ve bütün gemiler için okuma kapsamı gerekir.

## Adım adım
1. Sayfayı açın. Üstte verinin okunduğu zaman yazar.
2. Alanın **Alanın sahibi** sütununa bakın; değer yalnız bu kayıtta değişir.
3. **Eksik** sütunundaki yüksek sayılar için **Gereksinim ana kaydı** sayfasını açın.

## Durumlar ne anlama gelir
- **Gereksinim bazında okunur:** değer gemiye veya kontrole bağlıdır; burada toplam sayı yoktur.
- **Üründe henüz tutulmuyor:** bu alan için kayıt yeri yoktur; değer bilinmiyor.

## Yapamazsınız / dikkat
- Alanlar bu sayfadan eklenemez veya değiştirilemez.
- Sayfa yalnız okur; hiçbir kaydı değiştirmez. Uyum hükmü vermez ve uzman veya otorite kararının yerine geçmez.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
