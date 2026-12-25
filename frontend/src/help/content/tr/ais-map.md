---
key: ais-map
title: AIS konumu ve harita
roles: [Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [fleet-dashboard, fleet-control-tower, noon-report, voyage-live]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Filonuzdaki gemilerin AIS sağlayıcısından alınan son **AIS gözlemlerini** harita ve liste olarak gösterir: enlem, boylam, hız, rota ve gözlem zamanı.

## Kim kullanır
- **Ofis operasyon ekibi:** gemilerin son bildirilen konumuna bakar.
- **Teknik ve filo yöneticileri:** bir geminin ne zamandır AIS bildirmediğini görür.

## Başlamadan önce
- Operatörün sunucu ayarlarında bir AIS sağlayıcısı tanımlaması gerekir. Tanımlı değilse sayfa bunu açıkça söyler ve konum göstermez.
- Gemilerin MMSI numarası **Gemiler ve römorkörler** tanımında kayıtlı olmalıdır.

## Adım adım
1. Sayfayı açın; sağlayıcı yapılandırılmışsa gözlemler haritada ve listede görünür.
2. Haritadaki bir işaretin üzerine gelerek geminin adını, AIS gözlemi etiketini ve gözlem zamanını görün.
3. Listede durum, gemi veya gözlem zamanına göre süzün ve sıralayın; gözlemin ne kadar eski olduğuna bakın.
4. En güncel bilgiyi almak için **Yenile**yi seçin.

## Durumlar ne anlama gelir
- **Gözlendi:** sağlayıcı bu gemi için konum bildirdi; gözlem zamanı ve yaşı yanında yazar.
- **MMSI kayıtlı değil:** gemi tanımında MMSI yok; konum aranamaz.
- **Gözlem yok:** sağlayıcı bu gemi için konum bildirmedi.
- **Yapılandırılmadı (NOT_CONFIGURED):** AIS sağlayıcısı tanımlı değil; harita ve konum gösterilmez.

## Yapamazsınız / dikkat
- AIS gözlemi öğle raporu veya seyir defteri gibi insan kaydının yerine geçmez; resmi kayıt yerine kullanılmaz.
- AIS verisi gecikmeli, eksik veya hatalı olabilir; her konum gözlem zamanıyla birlikte okunmalıdır.
- Dış harita karoları varsayılan olarak kapalıdır (gizlilik); harita yalnız enlem ve boylam ızgarasıyla çizilir. Operatör açabilir.

## Sorun olursa
- **Sağlayıcı yapılandırılmadı uyarısı:** operatörden AIS sağlayıcısını tanımlamasını isteyin.
- **Sağlayıcıya ulaşılamıyor:** bir süre sonra **Yenile**yi deneyin.
- **Bir gemi listede yok veya MMSI kayıtlı değil:** gemi tanımındaki MMSI numarasını kontrol edin.

## İlgili sayfalar
