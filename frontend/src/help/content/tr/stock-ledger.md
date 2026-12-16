---
key: stock-ledger
title: Stok ve hareketler
roles: [Chief Engineer, Technical Superintendent, Purchasing]
permissions: [stock.read, stock.write]
related: [stock-locations, inventory-stock, critical-spares, purchase-orders]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Her malzemeden her yerde ne kadar olduğunu görürsünüz. Bakiye kaydedilen hareketlerden hesaplanır: giriş, çıkış, transfer, düzeltme ve sayım.

## Kim kullanır
- **Stok yetkisi olan gemi ve ofis personeli:** hareket ve sınır kaydeder.
- **Okuyanlar:** bakiye ve hareketleri görüntüler.

## Başlamadan önce
- Malzeme parça kataloğunda, yer ise aktif olmalıdır.
- Bir malzemenin ilk hareketi genellikle sayımdır.

## Adım adım
1. Liste her malzeme ve yeri bakiyesiyle gösterir; gemiye veya duruma göre süzün.
2. **Yeni** ile gemiyi seçip hareket kaydedin: sayım, çıkış, transfer veya düzeltme.
3. Miktarı ondalık için nokta kullanarak girin. Düzeltme gerekçe ister.
4. Çıkışta ilgili iş emrini seçebilirsiniz.
5. Tüm hareketleri görmek ve bu yerdeki asgari ve azami miktarı belirlemek için satırı açın.
6. Gemide bir kritik yedeği bu malzemeye bağlayabilirsiniz; sonra malzemeyi bir kez sayın.

## Durumlar ne anlama gelir
- **Bilinmiyor / Sayılmadı:** hiç hareket kaydedilmedi. Bu sıfır değildir.
- **Asgarinin altında, Sınırlar içinde, Azaminin üstünde:** bakiyenin bu yerdeki sınırlarla karşılaştırması.
- **Sınır tanımlı değil:** bakiye var, asgari veya azami yok.

## Yapamazsınız / dikkat
- Stok hiçbir zaman sıfırın altına inemez.
- Hareket değiştirilemez ve silinemez; düzeltmek için yeni hareket kaydedin.
- Kritik yedek bağı geri alınamaz ve eski sayımı kopyalanmaz. Bundan sonra stoğu yalnız bu hareketlerden gelir. İş emrinde kullanılıp henüz çıkışı yapılmamış miktar ayrı gösterilir ve düşülür. Düzeltmeden sonra veya birden çok yerden yalnız biri sayıldığında bakiyenin bu kullanımı içerip içermediği bilinemez. O zaman iki rakam **Tüketim çözümlenemedi** durumuyla birlikte gösterilir; gidermek için tüm yerleri sayın.
- Girişler satın alma siparişinden gelir.

## Sorun olursa
- **Yeterli stok yok:** bakiyeyi ve yeri kontrol edin veya malzemeyi sayın.
- **Stok bu arada değişti:** sayfayı yenileyin, bakiyeyi kontrol edip yeniden kaydedin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
