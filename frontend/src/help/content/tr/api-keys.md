---
key: api-keys
title: API anahtarları
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.connector.write]
related: [integration-hub, integration-events, vessel-registry, purchase-orders]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Dış bir sistemin (ERP, raporlama aracı, müşteri portalı) POSEIDON'daki gemi ve satın alma siparişi verilerini **yalnız okuyabilmesi** için süreli API anahtarı oluşturur ve gerektiğinde iptal edersiniz.

## Kim kullanır
- **Entegrasyon yetkisi olan yönetici:** anahtar oluşturur, kapsamını ve süresini seçer, iptal eder.
- **Dış sistemi kuran teknik kişi:** anahtarı yöneticiden güvenli bir yolla alır ve isteklerine ekler.

## Başlamadan önce
- Anahtarı kullanacak sistemi ve okuması gereken verileri (gemiler, satın alma siparişleri) belirleyin.
- Anahtar bir şirketle sınırlanacaksa şirket **Şirketler** sayfasında kayıtlı olmalıdır.

## Adım adım
1. **Yeni** komutunu seçin; anahtara tanınır bir ad verin, gerekiyorsa şirketi seçin.
2. Kapsamları işaretleyin ve geçerlilik gün sayısını yazın; **Anahtar oluştur**u seçin.
3. Görünen anahtarı **Kopyala** ile alın ve dış sistemin yöneticisine güvenli bir yolla iletin. Anahtar yalnız bir kez gösterilir.
4. Dış sistem her isteğe Authorization başlığında Bearer ve anahtarı ekleyerek gemi ve satın alma siparişi listelerini okur.
5. Artık kullanılmaması gereken bir anahtarı listede seçip **İptal et** ile gerekçe yazarak kapatın.

## Durumlar ne anlama gelir
- **Geçerli:** bitiş tarihine kadar kullanılabilir.
- **Süresi doldu:** bitiş tarihi geçti; istekler reddedilir.
- **İptal edildi:** bir kişi gerekçeyle kapattı; istekler reddedilir.

## Yapamazsınız / dikkat
- Anahtar yalnız okuma içindir; hiçbir kaydı değiştiremez.
- Sunucu anahtarın yalnız parmak izini (hash) ve ilk karakterlerini (anahtar ipucu) saklar; anahtar yeniden gösterilemez. Kaybolursa yenisini oluşturup eskisini iptal edin.
- Dakikada izin verilen istek sayısı sınırlıdır; sınırı aşan istekler geri çevrilir.
- Her kullanım güvenlik denetimine yazılır. Anahtarı e-posta gövdesine, sohbete veya koda yazmayın.

## Sorun olursa
- **Dış sistem erişim reddi alıyor:** anahtarın durumuna ve kapsamına bakın; süresi dolduysa yenisini oluşturun.
- **Anahtarı kopyalamadan sayfadan çıktınız:** anahtar kayboldu; yenisini oluşturup eskisini iptal edin.
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.

## İlgili sayfalar
