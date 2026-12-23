---
key: bulk-cargo-readiness
title: Dökme yük hazırlığı
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [cargo.case.read, cargo.detail.read, cargo.logistics.read]
related: [cargo-applicability, imdg-control, bulk-workspace, port-activity-sof]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa **katı dökme yük ve tahıl** için beyanları, numune ve laboratuvar belgelerini, yükleme planını ve stabilite belgesini gösterir. Biçimi bilinmeyen dosyalar da burada listelenir.

## Kim kullanır
- **Kaptan ve gemi zabitleri:** yük belgelerinde yazanı ve gemide gördüklerini kaydetmek için.
- **Kara operasyonu:** dosyaları okumak ve eksikleri görmek için.
- **DPA veya başka bir yetkili:** kendi yazmadığı dosyayı incelemek için.

## Başlamadan önce
- Listeyi görmek için `cargo.case.read`, yük ayrıntıları için `cargo.detail.read`, sefer ve yük birimleri için `cargo.logistics.read` izni gerekir.
- Yazmak için bu üç izinle birlikte `cargo.case.write` gerekir ve gemi düzenleme kapsamınızda olmalıdır.
- Gözlem için `cargo.observation.record`; incelemeler için `cargo.classification.verify`, `cargo.observation.review` veya `cargo.retraction.verify` gerekir.
- Bu izinler hiçbir hazır rolde yoktur; kiracı yöneticisi verir.
- Olumlu sonuç için şirketin, **Parametreler ve sistem tanımları** sayfasının **Şirket kuralları** sekmesinde onaylı bir **Yük kural seti** olmalıdır. Kural, inceleyen kişiyi o adım için belirtmelidir.

## Adım adım
1. **Yeni** düğmesine basın ve sorulursa gemiyi seçin; kayıtlı bir dosya için satırını açın. Yeni dosyada yükün biçimi **Katı dökme** olarak gelir.
2. Dökme yük çizelgesini veya tahıl bilgisini belgede yazdığı gibi girin.
3. Belgeler için **Satır ekle** düğmesini kullanın: yükleyici beyanı, numune alma belgesi, laboratuvar sonucu, nem içeriği, taşınabilir nem sınırı, tahıl izni, stabilite sonucu, yükleme planı.
4. Parti, yöntem, numune zamanı ve belgedeki değeri birimiyle yazın.
5. Kaydedin ve gönderin. Gemide gördüğünüzü **Dökme yükün durumu** veya **Tahıl planı** gözlemine yazın; onaylı yük kural seti yoksa bu gözlemlerin sonucu yalnız **Bilinmiyor** olabilir.
6. İnceleme, dosyayı yazmamış bir kişi tarafından yapılır. Onaylı yük kural seti varsa, kuralda belirtilen kişi sınıflandırmayı onaylayabilir ve bir kontrolü geçti olarak kabul edebilir.

## Durumlar ne anlama gelir
- **Taslak:** dosya düzenlenebilir; eksik bilgiyle kaydedilebilir.
- **Gönderildi:** metin kilitlidir; gözlem ve inceleme yapılabilir.
- **Geri çekme istendi:** başka bir kişinin kararı bekleniyor.
- **Geri çekildi** ve kapatılmış dosyalar geçmişte kalır, silinmez.
- **Bilinmiyor:** açık bir nokta var; nedenleri dosyada yazar. Hazır veya uygulanmaz anlamına gelmez.
- **Hazır:** dosya, gösterilen zamana kadar şirketin yük kural setini karşılıyor. Bir yük operasyonunu veya seferi serbest bırakmaz.
- **Hazır değil:** bir inceleme olumsuz bitti.

## Yapamazsınız / dikkat
- Üründe IMDG ve IMSBC içeriği ile ayrım tablosu yoktur. Bunları gemideki yayınlardan kontrol edin; şirketin kural seti uzman onayı değildir.
- Kural setinin yeni sürümünden sonra veya süre dolunca dosya, kişiler yeniden karar verene kadar **Bilinmiyor** olur.
- Karşılanmayan bir kontrol, düzeltmeden sonra da aynı kontrol kabul edilene kadar **Hazır değil** kalır. **Bilinmiyor** sonuçlu inceleme bunu kaldırmaz. Reddedilen sınıflandırma, yeni sürüm incelenene kadar kalır.
- Kaydedilmiş ama kabul edilmemiş her kontrol, kural seti onu istemese de **Hazır** sonucunu engeller.
- İstenen belgenin bitiş tarihi yazılmalıdır. Belge süresizse **Bitiş tarihi yok** alanında **Evet** seçin. Bağlı doküman yalnız yürürlükteyken sayılır.
- Dosyanın bir sürümünü yazan, gönderen veya dosyaya gözlem ekleyen kişi o gözlemleri inceleyemez.
- Bilinmeyen değeri boş bırakın; sıfır veya tahmin yazmayın.
- Bağlı sefer sürerken dosya kapatılamaz.
- Nem değeri taşınabilir nem sınırıyla karşılaştırılmaz. Yüklemeye uygunluk kararı gemide, basılı kurallar ve onaylı araçlarla insanlar tarafından verilir.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Yük ayrıntılarını görme yetkiniz yok:** bu, ayrıntı olmadığı anlamına gelmez; kiracı yöneticisine başvurun (13.03 §10).
- **Düzenleyemezsiniz uyarısı:** dosyada size açık olmayan bir sefer veya belge bağlı. Yetkisi olan biri düzenlesin.
- **Kayıt bu arada değişti:** **Yenile** düğmesine basıp adımı tekrarlayın.

## İlgili sayfalar
