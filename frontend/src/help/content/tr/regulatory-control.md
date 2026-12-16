---
key: regulatory-control
title: Mevzuat kontrol merkezi
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read]
related: [compliance-workspace, regulatory-coverage-matrix, regulatory-trace]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Mevzuat kontrol merkezi gereksinimleri kontrolleriyle birlikte gösterir. Planlanan maddeler, kayıtlı gereksinimler ve seçili geminin kontrol durumu yan yanadır.

## Kim kullanır
- **Regulatory / Assurance:** gereksinim, kaynak ve kontrol kayıtlarındaki eksikleri bulmak için.
- **DPA / HSEQ:** geminin gereksinim ve kontrol izini gözden geçirmek için.
- **Auditor:** denetimde gereksinimden kanıta giden yolu izlemek için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) ve bütün gemiler için okuma kapsamı gerekir.
- Geminin uygulanabilirlik ve kontrol bilgileri için ayrıca kontrol, kanıt, dosya ve uygulanabilirlik okuma yetkileri gerekir.

## Adım adım
1. Sayfayı açın. Üstte verinin okunduğu zaman yazar.
2. **Gemi** alanından bir gemi seçin. Uygulanabilirlik ve kontroller yalnız seçili gemi için okunur.
3. **Düzenleme grubu** ile listeyi tek bir koda daraltın veya **Ara** alanına bir kelime yazıp **Uygula** düğmesine basın.
4. **Uygulanabilir gereksinimlerin kontrolleri** sayısında **Bağlı kontrol yok** olanlara bakın.
5. Listede bir gereksinimi açın; yandaki panelde **Tüm izi göster** bölümünü açın; kaynak, sürüm, uygulanabilirlik ve bağlı kontroller burada yazar.

## Durumlar ne anlama gelir
- **Kayıtlı gereksinim yok:** konu planda vardır ama ürüne kaydedilmemiştir. Karşılanmış sayılmaz.
- **Kontrol bağlı, doğrulanmadı:** kontrol kaydı vardır ama güncel bir insan doğrulaması yoktur.
- **Bağlı kontrolleri bir kişi doğruladı:** her bağlı kontrolde güncel bir insan doğrulaması kayıtlıdır. Etkinlik yine bilinmiyor olabilir.
- **İnceleme gerekli:** kayıtlı değerlendirme güncel değildir veya sonuç net değildir.

## Yapamazsınız / dikkat
- Planlanan konular projenin çalışma planından gelir. Doğrulanmamış adaylardır; mevzuat metni veya tam liste değildir.
- Sayfa yalnız okur; hiçbir kaydı değiştirmez. Uyum hükmü vermez ve uzman veya otorite kararının yerine geçmez.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
