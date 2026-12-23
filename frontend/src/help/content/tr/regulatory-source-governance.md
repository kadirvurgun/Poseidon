---
key: regulatory-source-governance
title: Mevzuat kaynak yönetişimi
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read]
related: [sources, regulatory-versioning, regulatory-corpus]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Kaynak yönetişimi, beyan edilen her kaynağın otoritesini, sürümünü, kullanımını ve nitelendirme durumunu gösterir.

## Kim kullanır
- **Regulatory / Assurance:** gereksinim, kaynak ve kontrol kayıtlarındaki eksikleri bulmak için.
- **DPA / HSEQ:** geminin gereksinim ve kontrol izini gözden geçirmek için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) ve bütün gemiler için okuma kapsamı gerekir.

## Adım adım
1. Sayfayı açın. Üstte verinin okunduğu zaman yazar.
2. **Ara** alanına bir kelime yazıp **Uygula** düğmesine basın.
3. **Kullanım** satırında eski revizyonda kalan gereksinim sayısına bakın.
4. **Sürüm geçmişi** ile kaynağın revizyonlarını açın.
5. Kaynağı düzeltmek için adına basın; düzenleme kaynak taslağı ekranında yapılır.

## Durumlar ne anlama gelir
- **Taslak:** kayıt nitelendirilmemiştir; uzman incelemesi bekler.
- **Kural yaşam döngüsü (RAD-015):** Taslak → Prensipte onay → Resmî kabul → Yürürlük bekleniyor → Yürürlükte. Kural her seferinde bir adım ilerler; taslaktan sonraki her adım kanıt kaynağı konumu ve not ister ve bir önceki adımı kaydedenden farklı bir kişi tarafından kaydedilir. Resmî kabul için yayımlayan kuruluşun birincil metni bağlanmalıdır; bağlı değilse kayıt Prensipte onayda kalır. Zorunlu kontrolü yalnız **Yürürlükte** olan kural üretir. Bu kayıtlı bir yazılım nitelendirmesidir, hukuki durum değildir.
- **Eksik:** alan kaynakta beyan edilmemiştir.
- **Kaynak güncelliği bilinmiyor:** güncellik politikası yapılandırılmamıştır; hiçbir kaynak güncel olarak işaretlenmez.

## Yapamazsınız / dikkat
- Mevzuat metni yüklenmez ve saklanmaz. Yalnız başlık, otorite, referans ve sürüm gibi kaynak bilgileri tutulur.
- Sayfa yalnız okur; hiçbir kaydı değiştirmez. Uyum hükmü vermez ve uzman veya otorite kararının yerine geçmez.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
