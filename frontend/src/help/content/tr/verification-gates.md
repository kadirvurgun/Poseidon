---
key: verification-gates
title: Doğrulama adımları
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read, applicability.read, control.read, evidence.read, file.read]
related: [operational-control-library, why-engine, evidence-quality, regulatory-review]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir geminin her gereksinimi ve kontrolü için kaydı bulunmayan adımları gösterir.

## Kim kullanır
- **Regulatory / Assurance:** önce neyin tamamlanacağına karar vermek için.
- **DPA / HSEQ:** hangi kontrolü hâlâ bir kişinin doğrulaması gerektiğini görmek için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) gerekir.
- Gemi verisi için `applicability.read`, `control.read`, `evidence.read` ve `file.read` yetkileri de gerekir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. Listede gereksinimi bulun. Daha fazla satır için **Sonraki** düğmesine basın.
3. Her satırda **Kaydı bulunmayan adımlar** bilgisini okuyun.
4. Gereksinimi açın; eksik adımı sahibi olan ekranda yapın.

## Durumlar ne anlama gelir
- **Uygulanabilirlik kararı yok:** gereksinimin uygulandığını söyleyen güncel bir değerlendirme yoktur.
- **Bağlı kontrol yok / Kontrol yayımlanmamış / Bağlı kanıt yok:** bu kayıt eksiktir.
- **Geçerli insan doğrulaması yok:** hâlâ geçerli olan bir doğrulamayı kimse kaydetmemiştir.

## Yapamazsınız / dikkat
- Burada adım geçemez veya onaylayamazsınız. Açık adımı olmayan satır uygunluk kanıtı değildir.
- Güncel değerlendirmenin uygulanmaz olarak kaydettiği gereksinimler listede yoktur. Bilinmeyenler listede kalır.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** kayıt henüz girilmemiştir. Boş liste uygunluk kanıtı değildir.

## İlgili sayfalar
