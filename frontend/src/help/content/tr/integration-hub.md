---
key: integration-hub
title: Entegrasyon merkezi
roles: [Tenant Admin, Support / Engineering, Regulatory / Assurance]
permissions: [import.read, assurance.inspection.read, audit.read, integration.connector.read, integration.mapping.read, integration.run.read]
related: [connector-catalog, integration-mapping, integration-events, industry-assurance]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin dış sistemlerle (ERP, web kancası, REST API, SFTP, e-posta) bağlantılarını **entegrasyon profili** olarak tanımladığınız sayfadır. Profiller bir tabloda listelenir; buradan yeni profil oluşturur, görüntüler, düzenler, bağlantıyı test eder, etkinleştirir, pasifleştirir veya silersiniz. Bağlayıcı kataloğu, alan eşleştirmeleri ve aktarım çalıştırmaları **Gelişmiş entegrasyon araçları** bölümünden açılır.

## Kim kullanır
- **Tenant Admin ve Support / Engineering:** profilleri tanımlar, test eder ve etkinleştirir.
- **Regulatory / Assurance:** gelişmiş araçlardaki inceleme bekleyen aktarımları ve çalıştırmaları izler.

## Başlamadan önce
- Entegrasyonları yönetme yetkiniz yoksa tabloyu ve profilleri görüntüleyebilirsiniz; Yeni, Düzenle, Test, Etkinleştir, Pasifleştir ve Sil size açık değildir.
- Karşı sistemin adresini (https) ve operatörün gizli değer kasasındaki kaydın adını hazır bulundurun. Parola, belirteç veya anahtar bu sayfaya yazılmaz.
- ERP bağlantısı için karşı sistemin SAP S/4HANA, Microsoft Dynamics 365 Business Central veya Logo olduğunu bilin.

## Adım adım
1. Sayfayı açın. Tabloda arayın; durum, tür ve yön filtreleriyle listeyi daraltın.
2. **Yeni** düğmesine basın. Formun **Genel** bölümünde adı, şirketi, bağlantı türünü, yönü ve zamanlamayı seçin.
3. **Bağlantı** bölümünde adresi, kimlik doğrulama yöntemini ve gizli değer kaydının adını girin. **Kaydet** ile profil taslak olarak kaydedilir; eksik alanlar listelenir.
4. Tür **ERP sistemi** ise **ERP sistemi** alanını seçin. Profilin **Eşleştirme** sekmesi o sistemin **ERP eşleme şablonunu** gösterir: tedarikçi, satın alma siparişi, sipariş satırı ve satın alma faturası için POSEIDON alanı, ERP alanı, zorunluluk ve yön (POSEIDON → ERP veya ERP → POSEIDON).
5. Giden bir profilde formun **Eşleştirme** bölümünde **Gönderilecek olaylar** kutularını işaretleyin (gelen profillerde olay seçilmez). Profil görünümündeki **Olaylar** sekmesi gönderilenleri listeler.
6. **Bağlantıyı test et** düğmesine basın. Sunucu gerçek bir istek gönderir; sonuç **Son bağlantı testi** sütununda görünür.
7. Eksik kalmayan ve aynı sürümü başarıyla test edilmiş profili **Etkinleştir** ile açın. Değiştirmek veya silmek için önce **Pasifleştir**'e basın.
8. Gelişmiş eşleme veya çalıştırma incelemesi için **Gelişmiş entegrasyon araçları** bölümündeki **Bağlayıcı kataloğu**, **Alan eşleştirmeleri** veya **Aktarım çalıştırmaları ve olaylar** bağlantısını açın.

## Durumlar ne anlama gelir
- **Taslak:** profil kaydedildi ama henüz etkin değil; eksik alanları olabilir.
- **Etkin:** seçilen olaylar dış sisteme gönderilir.
- **Pasif:** gönderim durdu; profil yeniden düzenlenebilir.
- **Doğrulanmadı (ERP eşleme şablonu):** şablon gerçek bir müşteri sistemiyle test edilmedi. Alan adlarını müşterinin sürümünde doğrulayın; başarılı bir bağlantı testi de şablonu doğrulanmış yapmaz.
- **Profil o zamandan beri değişti, yeniden test edin:** son test eski bir sürüme aittir.

## Yapamazsınız / dikkat
- Etkin profil değiştirilemez ve silinemez; önce pasifleştirin.
- Operatör şirket içi ağ adreslerine de izin vermediyse yalnız https ve genel internet adresleri kabul edilir; yönlendirmeler izlenmez, 10 saniyede yanıt gelmezse test zaman aşımı sayılır.
- Oturum açan bir bağlantı testi ve etkinleştirme yalnız sunucu yöneticisinin izin verdiği adresler listesindeki adreslerle yapılır; **İzinli adres listesi** alanı adresin listede olup olmadığını gösterir.
- Örnek (kurgusal) kayıt etkinleştirilemez.
- Bağlantı testi şimdilik yalnız HTTPS bağlantılarında vardır.
- Silme kalıcıdır; profilin teslim geçmişi de silinir.
- Kayıt sonrası profilin şirketi değiştirilemez.

## Sorun olursa
- **Profil siz bakarken değişti:** güncel sürüm yüklendi; değişikliğinizi tekrar girin.
- **Bu sürümün başarılı bağlantı testini yapın:** profili değiştirdiyseniz testi yeniden çalıştırın.
- **Eşleme şablonları yüklenemedi:** bağlantınızı kontrol edip sayfayı yenileyin.
- **Bu şirkette aynı adda başka bir profil var:** farklı bir ad verin.

## İlgili sayfalar
