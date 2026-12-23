---
key: compliance-workspace
title: Uyum çalışma alanı
roles: [Regulatory / Assurance, DPA / HSEQ, Master]
permissions: [regulatory.draft.read]
related: [applicability, regulatory-trace, regulatory-review]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Uyum çalışma alanı tek bir gemi için çalışır. Beyan edilen gemi profili, uygulanabilirlik sayıları ve gereksinim listesi aynı sayfadadır.

## Kim kullanır
- **Regulatory / Assurance:** gereksinim, kaynak ve kontrol kayıtlarındaki eksikleri bulmak için.
- **DPA / HSEQ:** geminin gereksinim ve kontrol izini gözden geçirmek için.
- **Master:** gemisi için kayıtlı gereksinim ve kontrolleri görmek için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) ve bütün gemiler için okuma kapsamı gerekir.
- Geminin uygulanabilirlik ve kontrol bilgileri için ayrıca kontrol, kanıt, dosya ve uygulanabilirlik okuma yetkileri gerekir.

## Adım adım
1. Sayfayı açın. Üstte verinin okunduğu zaman yazar.
2. **Gemi** alanından bir gemi seçin. Uygulanabilirlik ve kontroller yalnız seçili gemi için okunur.
3. **Beyan edilen gemi profili** bölümünde eksik veya bilinmeyen alanlara bakın.
4. Sayılardan sonra **İnceleme gerekli** ve **Bağlı kontrol yok** olan gereksinimleri açın.
5. **Uyum pasaportunu aç** ile geminin kontrol ve kanıtlarına geçin.

## Durumlar ne anlama gelir
- **Değerlendirilmedi:** bu gereksinim için geçerli bir uygulanabilirlik sonucu yoktur. Durum bilinmiyor.
- **İnceleme gerekli:** kayıtlı değerlendirme güncel değildir veya sonuç net değildir.
- **Bağlı kontrol yok:** gereksinim uygulanır ama en az bir kuralı için kontrol bağlanmamıştır.
- **Kontrol bağlı, doğrulanmadı:** kontrol kaydı vardır ama güncel bir insan doğrulaması yoktur.
- **Bağlı kontrolleri bir kişi doğruladı:** her bağlı kontrolde güncel bir insan doğrulaması kayıtlıdır. Etkinlik yine bilinmiyor olabilir.

## Yapamazsınız / dikkat
- Sayfa yalnız okur; hiçbir kaydı değiştirmez. Uyum hükmü vermez ve uzman veya otorite kararının yerine geçmez.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
