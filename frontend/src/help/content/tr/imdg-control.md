---
key: imdg-control
title: IMDG yük kontrolü
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [cargo.case.read, cargo.detail.read, cargo.logistics.read]
related: [cargo-applicability, bulk-cargo-readiness, dangerous-goods-response, voyage-live]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa **paketli tehlikeli yüklerin** beyanlarını, belgelerini, gemide görülenleri ve bağımsız incelemeleri gösterir. Biçimi bilinmeyen dosyalar da burada listelenir.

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
1. Listeden bir dosyanın satırını açın. Yeni dosya için **Yeni**, taslağı değiştirmek için **Düzenle** düğmesini kullanın.
2. UN numarası, uygun sevkiyat adı, sınıf ve paketleme grubunu yalnız belgede yazıyorsa girin.
3. Beyanı, manifestoyu, istif planını ve diğer belgeleri **Belgeler ve referanslar** bölümüne ekleyin.
4. Dosya gönderildikten sonra **Gözlem kaydet** adımlarından birini açın: ayrım, etiket ve işaretler, uyumluluk. Ne gördüğünüzü ve zamanını yazın.
5. Dosyayı yazmamış bir kişi **Sınıflandırmayı incele** adımında **Sonuçsuz** veya **Reddedildi** seçer ve gerekçe yazar.
6. Gözlemler de aynı şekilde incelenir: **Bilinmiyor** veya **Karşılanmıyor**.
7. Onaylı yük kural seti varsa, kuralda belirtilen bir kişi **Sınıflandırmayı onayla** adımını açar, şirketin her sorusunu yanıtlar ve gerekçe yazar.
8. **Kontrolü geçti olarak kabul et** adımı da böyledir; yalnız iyi sonuç bildiren gözlem için açılır. **Uygulanmaz olarak kabul et** için gözlem bunu bildirmiş olmalı ve kural buna izin vermelidir.
9. Kabul edilmiş bir kontrol yanlışsa inceleyen kişi **Kabulü geri al** adımını açar. Önceki karar görünür kalır ve yeni bir kontrol gerekir.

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
