# SCREENS-TECHNICAL — Teknik ve PMS ekranları

Durum: `AUTHORED_UNVERIFIED`. Hiçbir test, derleme, typecheck veya tarayıcı yolculuğu çalıştırılmadı (DEFERRED).
Kaynak: 13.05 "Modül Ağacı" satır 72-91 (Teknik ve PMS); 59.04 Rev2 §243-244 (PMS_RELIABILITY_V1) ve `/api/v1/pms` rotaları; 63.01 (satın alma siparişi yalnız ERP otoritesindedir). 13.05'teki `/api/v1/<screen-id>` adresleri 59.04'te emekli meta veridir.

## Açılan ekranlar (`/app/<screen-id>[/<gemi>]`)

| 13.05 Screen ID | Yetki | Veri |
|---|---|---|
| `technical-workspace` | `equipment.read` | Mevcut PMS komuta merkezi bölümleri + ekipman listesi. Birleşik hazırlık sonucu yok |
| `job-pool` | `equipment.read`, `maintenance.read` | Mevcut bakım işleri ve planlar; iş ekleme mevcut uçla |
| `maintenance-history` | + `workorder.read` | Yeni okuma ucu: bağımsız doğrulanmış/kapatılmış iş emirleri |
| `equipment-component-profile` | `equipment.read` | Ekipman satırlarından `?id=` ile açılır (13.05: menüde değil) |
| `running-hours-meter`, `condition-monitoring` | `equipment.read`, `maintenance.read` | Mevcut ölçüm noktaları ve okumalar; kayıt mevcut panelle |
| `spare-parts-catalog`, `inventory-stock` | `spare.read` | Mevcut kritik yedek kaydının iki görünümü; ikinci stok defteri yok |
| `supplier-order-tracking` | `spare.read` | Mevcut teknik talepler ve ERP dışa aktarım referansı; sipariş durumu UNKNOWN |
| `asset-reliability` | `equipment.read` | Yeni okuma ucu: son bakım, sonraki vade, açık arıza |
| `reliability-analytics` | `equipment.read`, `defect.read`, `operations.downtime.read` | Yeni okuma ucu: dönem seçimli hesap |

## Backend

- `GET /api/v1/pms/maintenance-history`, `GET /api/v1/pms/asset-reliability`, `GET /api/v1/pms/reliability` (NATIVE-READ-1, `TechnicalScreenEndpoints`).
- Yeni denetim kodları: `MaintenanceHistoryRead`, `AssetReliabilityRead`, `ReliabilityAnalyticsRead`.
- `ReliabilityPolicy` (Domain): teyitli arıza = insan değerlendirmesi + doğrulanmış "Technical Failure" duruşu. Duruş süresi ekipman başına aralık birleşimidir. Giderilme için güncel arıza revizyonunun servise dönüş kaydı gerekir.
- Migration, yeni tablo, yeni yazma ucu, yeni yetki ve yeni seed yok; mevcut sentetik fixture'lar bu kayıtları kapsar.

## Veri yetersizliği

- MTBF her zaman UNKNOWN: çalışma saati okumaları üründe doğrulanmaz. Teyitli arıza yoksa NOT_ESTIMABLE.
- Tekrar oranı UNKNOWN: arıza modu kaydedilmiyor. Eğilim hesaplanmaz: doğrulanmış okuma yok.
- 500 kaydı aşan kaynak kesilmez, görünüm UNKNOWN olur. Yetkisiz kaynak ACCESS_REQUIRED olur.
- Güvenilirlik analitiği yalnız arızaya bağlı duruşları sayar; bağlı olmayan teknik duruşların sayısını ayrıca bildirir.

## Yapılmayanlar (kayıt veya kaynak yok, ekranda "Bu üründe tutulmayanlar" altında)

- İş havuzu: tahmini süre, rütbe/yeterlilik, izin, risk değerlendirmesi, kontrol listesi, yedek, takım.
- Ekipman kartı: parça no, arıza sonucu, bakım stratejisi, garanti, çizim, el kitabı. Kondisyon, yedeklilik ve servise dönüş doğrulaması.
- Durum izleme: eşik değerlerinin gösterimi (API yalnız politika sürümünü verir).
- Stok: rezerve/kullanılabilir miktar, yeniden sipariş noktası, lot, son kullanma, sayım farkı. Katalog: üretici, fiyat, tedarikçi, raf ömrü, tehlikeli madde.
- Sipariş: ERP sipariş beslemesi (sipariş no, tedarikçi, tarih, sevkiyat, teslim alma).
- Bakım geçmişinde tekrar arıza işareti.

## Yazılan testler (DEFERRED)

- `tests/Poseidon.Domain.Tests/ReliabilityPolicyTests.cs`: 6 test metodu.
- `tests/Poseidon.Api.Tests/TechnicalScreenApiTests.cs`: 3 PostgreSQL testi.
- `frontend/src/product/TechnicalScreensWorkspace.test.tsx`: rota, menü, sözleşme ve ekran testleri.

## Entegrasyonda yapılacaklar

OpenAPI dışa aktarımı, `api.d.ts`, `route-snapshot.v1.json` ve S1 sayıları yeniden üretilecek. 17 dil kataloğu dolduruldu; TR/EN dışındakiler makine taslağıdır, insan incelemesi yoktur. Kılavuzlar TR/EN, `reviewed: false`, ekran görüntüsü yok.
