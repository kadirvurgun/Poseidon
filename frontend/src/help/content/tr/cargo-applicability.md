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
Bu sayfa bir geminin bütün **yük dosyalarını** gösterir. Her dosya bir yükün beyanını, belgelerini, seferini ve geçmişini tutar. Hangi yük kuralının geçerli olduğuna sayfa karar vermez; sonuç **Belirlenmedi** kalır.

## Kim kullanır
- **Kaptan ve gemi zabitleri:** yük belgelerinde yazanı ve gemide gördüklerini kaydetmek için.
- **Kara operasyonu:** dosyaları okumak ve eksikleri görmek için.
- **DPA veya başka bir yetkili:** kendi yazmadığı dosyayı incelemek için.

## Başlamadan önce
- Listeyi görmek için `cargo.case.read`, yük ayrıntıları için `cargo.detail.read`, sefer ve yük birimleri için `cargo.logistics.read` izni gerekir.
- Yazmak için bu üç izinle birlikte `cargo.case.write` gerekir ve gemi düzenleme kapsamınızda olmalıdır.
- Gözlem için `cargo.observation.record`; incelemeler için `cargo.classification.verify`, `cargo.observation.review` veya `cargo.retraction.verify` gerekir.
- Bu izinler hiçbir hazır rolde yoktur; kiracı yöneticisi verir.

## Adım adım
1. Sayfayı açıp bir gemi seçin. Üstte geminin kayıtlı türü ve IMO numarası görünür.
2. **Yeni yük dosyası** bölümünü açın. Kod, yükün adı, yükün biçimi ve beyan edeni yazın.
3. Bildiğiniz diğer alanları belgeden aynen geçirin. Sıcaklık, miktar, ambalaj, yük birimi ve belge için **Satır ekle** düğmesini kullanın.
4. **Kaydet** düğmesine basın. Eksik alanlar ve kayıtlı olmayan belgeler dosyada listelenir.
5. Beyan hazır olunca **Onaya gönder** düğmesine basın. Dosya eksik olsa da gönderilir, ama eksikler görünür kalır.
6. Düzeltme gerekirse **Düzeltme başlat** adımına gerekçe yazın; yeni sürüm açılır, eski sürüm geçmişte kalır.
7. Dosya yanlış açıldıysa **Geri çekme iste** adımında nedeni seçin. Kararı, dosyayı yazmamış başka bir kişi verir.

## Durumlar ne anlama gelir
- **Taslak:** dosya düzenlenebilir; eksik bilgiyle kaydedilebilir.
- **Gönderildi:** metin kilitlidir; gözlem ve inceleme yapılabilir.
- **Geri çekme istendi:** başka bir kişinin kararı bekleniyor.
- **Geri çekildi** ve kapatılmış dosyalar geçmişte kalır, silinmez.
- **Bilinmiyor:** olumlu sonuç için gereken kaynak yok. Hazır veya uygulanmaz anlamına gelmez.
- **Hazır değil:** bir inceleme olumsuz bitti.

## Yapamazsınız / dikkat
- Olumlu sonuç verilemez: üründe uzman onaylı yük kural seti, IMDG ve IMSBC içeriği ve ayrım tablosu yoktur.
- Dosyanın bir sürümünü yazan, gönderen veya dosyaya gözlem ekleyen kişi o gözlemleri inceleyemez.
- Bilinmeyen değeri boş bırakın; sıfır veya tahmin yazmayın.
- Bağlı sefer sürerken dosya kapatılamaz.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Yük ayrıntılarını görme yetkiniz yok:** bu, ayrıntı olmadığı anlamına gelmez; kiracı yöneticisine başvurun (13.03 §10).
- **Düzenleyemezsiniz uyarısı:** dosyada size açık olmayan bir sefer veya belge bağlı. Yetkisi olan biri düzenlesin.
- **Kayıt bu arada değişti:** **Yenile** düğmesine basıp adımı tekrarlayın.

## İlgili sayfalar
