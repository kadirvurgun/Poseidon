---
key: equipment-types
title: Ekipman tipleri
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [technical-workspace, part-catalog, pms-command-center]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin ekipman tipi kataloğunu tanımlarsınız: kod, ad ve kullanıyorsanız kategori ile açıklama (örneğin ana makine, jeneratör, pompa, vinç, çekme vinci). Katalog kiracı geneldir; gemiye bağlı değildir. Ekipman hiyerarşisindeki ekipman kayıtları ve parça kataloğundaki parçalar tiplerini bu listeden seçer.

## Kim kullanır
- **Kiracı yöneticisi / teknik süperintendent:** ekipman tipi ekler, düzenler, siler veya pasife alır.
- **Diğer kullanıcılar:** listeyi görüntüler; ekipman düzenleyenler ekipman formunda tip seçer.

## Başlamadan önce
- Ekipman tipi eklemek ve değiştirmek için kiracı genelinde dizin yönetim yetkisi gerekir.
- Kodlarınızı kendiniz belirleyin; ürün klas onaylı bir ekipman listesi getirmez.

## Adım adım
1. Liste tüm ekipman tiplerini gösterir; arama (kod, ad, kategori), durum filtresi, sıralama ve dışa aktarma kullanılabilir.
2. **Yeni** ile kod ve ad girin; kategori ve açıklama isteğe bağlıdır. Kod büyük harf, rakam, tire, nokta veya alt çizgi içerir, kiracıda tektir ve sonradan değiştirilemez.
3. Bir satırı açıp **Düzenle** ile adı, kategoriyi veya açıklamayı değiştirin.
4. Kullanılmayan ekipman tipini **Sil** ile silebilirsiniz; artık seçilmeyecek tipi **Pasife al** ile 3–500 karakterlik gerekçe girerek pasife alın.
5. Pasif ekipman tipini kayıt sayfasında **Aktifleştir** ile geri açın.
6. Ekipman formunda tipi **Ekipman tipi** listesinden seçin. Yalnız aktif tipler sunulur; sonradan pasife alınan tip, onu taşıyan kayıtta korunur.

## Durumlar ne anlama gelir
- **Aktif:** ekipman tipi ekipmanlar için seçilebilir.
- **Pasif:** ekipman tipi silinmez; onu kullanan ekipman tipi korur, ancak tip yeni seçimde sunulmaz.
- **Kullanımda:** en az bir ekipman kaydı veya katalog parçası tipi kullanıyor (kodu ya da adıyla birebir aynı bağsız metin de sayılır). Silinemez.
- **İnceleme gerekli:** bir ekipman kaydı katalogdan önce yazılmış ve tam olarak tek bir katalog tipiyle eşleşmeyen serbest metin bir tip taşıyor. Katalog tipini bir kişi seçmelidir; tahmin yapılmaz.

## Yapamazsınız / dikkat
- Kullanımdaki ekipman tipi silinemez; bunun yerine pasife alın.
- Kod, tip oluşturulduktan sonra değiştirilemez.
- Ekipman tipi şirketinizin kendi sözlüğüdür; klas onaylı ekipman listesi veya üretici kataloğu değildir ve ekipmanın hizmete uygun olduğunu göstermez.
- Her değişiklik işlem geçmişine yazılır.

## Sorun olursa
- **Bu kod zaten kullanılıyor:** farklı bir kod seçin.
- **Bu ekipman tipi kullanımda olduğu için silinemez:** bunun yerine pasife alın.
- **Ekipman tipi pasif; aktif bir tip seçin:** ekipman formunda aktif bir tip seçin veya tipi burada yeniden aktifleştirin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
