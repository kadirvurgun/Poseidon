---
key: dangerous-goods-response
title: Tehlikeli yük müdahalesi
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [emergency.dangerous_goods_response.read, cargo.case.read]
related: [imdg-control, emergency-readiness, safety-events, document-compare]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa açık yük dosyalarında **kayıtlı acil durum belgelerini** tek yerde gösterir: EmS referansı, MFAG referansı, güvenlik bilgi formu, müdahale planı. Müdahale tavsiyesi üretmez.

## Kim kullanır
- **Kaptan ve gemi zabitleri:** acil durumda kayıtlı belgeleri hızlı bulmak için.
- **DPA ve kara operasyonu:** gemiyle aynı belgelere bakmak için.

## Başlamadan önce
- `emergency.dangerous_goods_response.read` ve `cargo.case.read` izinleri gerekir.
- Yük ayrıntıları için `cargo.detail.read`, istif yeri için `cargo.logistics.read`, belge bağlantıları için `file.read` gerekir. Göremediğiniz bölüm boş değil, yetkisiz olarak yazılır.
- Sayfa çevrimdışı çalışmaz. Basılı kopyaları gemide bulundurun.

## Adım adım
1. Gerçek bir acil durumda önce geminin yöntemlerini ve gemideki basılı EmS ile MFAG'ı uygulayın.
2. Sayfayı açıp gemiyi seçin.
3. Yük dosyasını açın. Beyan edilen yük bilgisi, istif yeri ve belgeler görünür.
4. **Kayıtlı olmayan belgeler** listesinde eksik olanlara bakın; o belgeleri gemide basılı kopyada arayın.
5. **Geminin kayıtlı belgeleri** bölümünden bir belgeyi açın.

## Durumlar ne anlama gelir
- **Kayıtlı değil:** kimse bu belgeyi dosyaya yazmadı. Belge yok anlamına gelmez.
- **Bilinmiyor:** dosyanın incelemesi henüz tamamlanmadı.
- **Hazır:** dosya şirketin yük kural setini karşılıyor. Acil durum hakkında bir şey söylemez.
- **Hazır değil:** dosyadaki bir inceleme olumsuz bitti.

## Yapamazsınız / dikkat
- EmS ve MFAG metinleri üründe yoktur; sayfa yalnız yazılmış referansları gösterir.
- Buradan kayıt yazılmaz ve düzeltilmez; dosya kendi sayfasında düzenlenir.
- Liste eksik olabilir. Gemide başka tehlikeli yük olmadığını göstermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Yük ayrıntılarını görme yetkiniz yok:** bu, ayrıntı olmadığı anlamına gelmez; kiracı yöneticisine başvurun (13.03 §10).

## İlgili sayfalar
