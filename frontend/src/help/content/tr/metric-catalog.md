---
key: metric-catalog
title: Gösterge kataloğu
roles: [Shore Operations, Technical Superintendent, DPA / HSEQ]
permissions: [directory.read]
related: [executive-dashboard, analytics-reports, data-trust-center]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Gösterge kataloğu, sistemdeki her göstergenin **tanımını, birimini, sahibini ve kaynağını** gösterir. Cevapladığı soru şudur: "Panodaki bu sayı tam olarak neyi sayıyor ve şu anda hesaplanabiliyor mu?"

## Kim kullanır
- **Shore Operations / Technical Superintendent / DPA / HSEQ:** bir sayıyı yorumlamadan önce tanımını okumak için.

## Başlamadan önce
- Dizin okuma yetkisi (`directory.read`) ve en az bir operasyon göstergesinin okuma yetkisi gerekir.
- Yalnız okuma yetkiniz olan göstergeler listelenir.

## Adım adım
1. Sayfayı açın ve göstergeyi **Tanım** sütununda bulun. Satırı açınca güncel değer, nedenler ve **Teknik ayrıntılar** altında gösterge kimliği ile sürümü görünür.
2. **Birim**, **Sahibi** ve **Kaynak** sütunlarını okuyun. Kaynak, analiz belgesindeki yeri gösterir.
3. **Hesaplanabiliyor mu?** sütununda durumu görün.
4. Kısmi veya hesaplanamayan göstergelerde satırı açıp nedeni okuyun.
5. Yeniden kontrol etmek için **Yenile** düğmesine basın.

## Durumlar ne anlama gelir
- **Hesaplanıyor:** kapsamınızdaki tüm gemilerin kaynağı okundu.
- **Kısmi veri:** bazı gemiler veya kayıtlar sayılamadı; değer en az değerdir.
- **Hesaplanamıyor:** kaynak yok veya okunamadı. Değer Bilinmiyor olarak görünür; sıfır değildir.
- **Gizli: küçük grup:** kişileri korumak için küçük sayılar gösterilmez.
- **Yalnızca pilot dönemi için hesaplanır:** gösterge, pilot programı sayfasındaki dönemle çalışır.

## Yapamazsınız / dikkat
- Bu sayfada gösterge eklenemez, tanım veya formül değiştirilemez.
- Katalogda hedef değer ve eşik yoktur; kaynak belgelerde onaylı değer bulunmadığı için uydurulmaz.
- Değerler beyan edilen kayıtlara dayanır ve doğrulanmamıştır.

## Sorun olursa
- **Durum okunamadı:** o göstergenin anlık hesabı alınamadı. **Yenile** düğmesine basın; diğer satırlar geçerlidir.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).

## İlgili sayfalar
