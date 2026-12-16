---
key: part-catalog
title: Parça kataloğu
roles: [Tenant Admin, Technical Superintendent]
permissions: [directory.read, directory.write]
related: [vessel-types, spare-parts-catalog, equipment-types]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin parça kataloğunu tanımlarsınız: parça kodu, adı, üreticisi, üretici parça numarası, sayım birimi ve **Ayarlar › Tanımlar › Ekipman tipleri** listesinden seçilen isteğe bağlı ekipman tipi. Katalog kiracı geneldir; gemiye bağlı değildir. Stok, sipariş ve kritik yedek parça kayıtları gemi bazında ayrı sayfalarda tutulur.

## Kim kullanır
- **Kiracı yöneticisi / teknik süperintendent:** parça ekler, düzenler, siler veya pasife alır.
- **Diğer kullanıcılar:** listeyi görüntüler.

## Başlamadan önce
- Parça eklemek ve değiştirmek için kiracı genelinde dizin yönetim yetkisi gerekir.

## Adım adım
1. Liste tüm parçaları gösterir; arama (kod, ad, üretici, üretici parça numarası), durum filtresi, sıralama ve dışa aktarma kullanılabilir.
2. **Yeni** ile kod, ad ve birim girin; üretici, üretici parça numarası, ekipman tipi ve notlar isteğe bağlıdır. Kod büyük harf, rakam, tire, nokta veya alt çizgi içerir ve kiracıda tektir.
3. Ekipman tipini aktif tipler listesinden seçin (isteğe bağlı). Sonradan pasife alınmış bir tipi zaten taşıyan parça onu korur; o tip yeniden seçilemez.
4. Bir satırı açıp **Düzenle** ile bilgileri değiştirin.
5. Kullanılmayan parçayı **Sil** ile silebilirsiniz; artık kullanılmayacak parçayı **Pasife al** ile 3–500 karakterlik gerekçe girerek pasife alın.
6. Pasif parçayı kayıt sayfasında **Yeniden aktif et** ile geri açın.

## Durumlar ne anlama gelir
- **Aktif:** yeni kayıtlarda kullanılabilir.
- **Pasif:** yeni kayıtlarda önerilmez; mevcut kayıtlar korunur. Parça silinmez.
- **İnceleme gerekli (ekipman tipi):** parça, katalogdan önce yazılmış ve tam olarak tek bir katalog tipiyle eşleşmeyen serbest metin bir ekipman tipi taşıyor. Katalog tipini bir kişi seçmelidir; tahmin yapılmaz. Seçimi temizlemek kayıtlı metni geri getirir.

## Yapamazsınız / dikkat
- Kullanımdaki parça silinemez; pasife alınır.
- Katalog parçası stok, sipariş veya onay değildir; bir ekipmana uygun olduğunu söylemez.
- Her değişiklik işlem geçmişine yazılır.

## Sorun olursa
- **Bu kod zaten kullanılıyor:** farklı bir kod seçin.
- **Bu ekipman tipi pasif:** aktif bir tip seçin ya da tipi Ekipman tipleri sayfasında yeniden aktif edin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
