---
key: regulatory-trace
title: Mevzuat izlenebilirliği
roles: [Regulatory / Assurance, DPA / HSEQ, Auditor]
permissions: [regulatory.draft.read]
related: [audit-ready, regulatory-library, regulatory-versioning]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
İzlenebilirlik sayfası her gereksinimin izini açık gösterir: kaynak revizyonu, uygulanabilirlik, kontrol, kanıt sayısı ve son insan doğrulaması.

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
4. Bağlı kaynak revizyonu ile güncel revizyonu karşılaştırın.
5. Kontrolde **Son insan doğrulaması** ve **Bağlı kanıt kayıtları** alanlarına bakın.

## Durumlar ne anlama gelir
- **Kaydedilmedi:** bu alanda kayıt yoktur; yapılmadığı veya yapıldığı söylenemez.
- **Kontrol bağlı, doğrulanmadı:** kontrol kaydı vardır ama güncel bir insan doğrulaması yoktur.
- **Bağlı kontrolleri bir kişi doğruladı:** her bağlı kontrolde güncel bir insan doğrulaması kayıtlıdır. Etkinlik yine bilinmiyor olabilir.
- **Değerlendirilmedi:** bu gereksinim için geçerli bir uygulanabilirlik sonucu yoktur. Durum bilinmiyor.

## Yapamazsınız / dikkat
- Bir gereksinimde en çok beş kontrol gösterilir. Kalanlar uyum pasaportundadır.
- Sayfa yalnız okur; hiçbir kaydı değiştirmez. Uyum hükmü vermez ve uzman veya otorite kararının yerine geçmez.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
