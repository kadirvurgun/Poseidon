---
key: cargo-applicability
title: Yük uygulanabilirliği
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [cargo.case.read, cargo.detail.read, cargo.logistics.read]
related: [imdg-control, bulk-cargo-readiness, dangerous-goods-response, vessel-type-hub]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa bir geminin bütün **yük dosyalarını** gösterir. Her dosya bir yükün beyanını, belgelerini, seferini ve geçmişini tutar. Sonuç, şirketin onayladığı yük kural setinden ve kişilerin incelemelerinden çıkar. Sayfa kendi başına karar vermez.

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
1. Sayfa, görebildiğiniz tüm gemilerin yük dosyalarını listeler; tek gemi için listenin üstündeki **Gemi** alanını kullanın. Bir satır dosyayı okunur hâlde açar. Gemi seçilince geminin kayıtlı türü ve IMO numarası görünür.
2. **Yeni** düğmesine basın ve sorulursa gemiyi seçin. Kod, yükün adı, yükün biçimi ve beyan edeni yazın.
3. Bildiğiniz diğer alanları belgeden aynen geçirin. Sıcaklık, miktar, ambalaj, yük birimi ve belge için **Satır ekle** düğmesini kullanın.
4. **Kaydet** düğmesine basın. Eksik alanlar ve kayıtlı olmayan belgeler dosyada listelenir.
5. Beyan hazır olunca **Onaya gönder** düğmesine basın. Dosya eksik olsa da gönderilir, ama eksikler görünür kalır.
6. Düzeltme gerekirse **Düzeltme başlat** adımına gerekçe yazın; yeni sürüm açılır, eski sürüm geçmişte kalır.
7. Dosya yanlış açıldıysa **Geri çekme iste** adımında nedeni seçin. Kararı, dosyayı yazmamış başka bir kişi verir.
8. Hazır sonucu için açık bir sefer bağlayın ve istenen belgeleri kaydedin. Kuralda belirtilen kişiler sınıflandırmayı onaylar ve her zorunlu kontrolü kabul eder. Adımlar **IMDG yük kontrolü** sayfasında anlatılır.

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

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Yük ayrıntılarını görme yetkiniz yok:** bu, ayrıntı olmadığı anlamına gelmez; kiracı yöneticisine başvurun (13.03 §10).
- **Düzenleyemezsiniz uyarısı:** dosyada size açık olmayan bir sefer veya belge bağlı. Yetkisi olan biri düzenlesin.
- **Kayıt bu arada değişti:** **Yenile** düğmesine basıp adımı tekrarlayın.

## İlgili sayfalar
