---
key: why-engine
title: Uygulanabilirlik gerekçeleri
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read, applicability.read, control.read, evidence.read, file.read]
related: [applicability, applicability-rule-builder, verification-gates, compliance-workspace]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, kayıtlı değerlendirmenin bir geminin her kuralı için sonuca nasıl vardığını gösterir. Kayıtlı yanıtı tekrarlar, yeniden değerlendirme yapmaz.

## Kim kullanır
- **Regulatory / Assurance:** sonucu engelleyen alanı bulmak için.
- **DPA / HSEQ:** bir gereksinimin gemiye neden uygulandığını açıklamak için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) gerekir.
- Gemi verisi için `applicability.read`, `control.read`, `evidence.read` ve `file.read` yetkileri de gerekir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. Her kuralın sonucuna bakın.
3. Ölçüt tablosunda bilinmeyen veya karşılanmayan satırları bulun.
4. Alan eksikse geminin mevzuat profilini tamamlayın. Sonra uygulanabilirlik ekranında yeniden değerlendirin.

## Durumlar ne anlama gelir
- **Karşılandı / Karşılanmadı:** tek bir ölçüt için kayıtlı yanıttır.
- **Bilinmiyor:** geminin bu alan için kullanılabilir değeri yoktur. Kural incelemede kalır.
- **İnceleme gerekli:** değerlendirme yoktur, güncelliğini yitirmiştir veya bir kişinin karar vermesi gerekir.

## Yapamazsınız / dikkat
- Sayfa alanların adını gösterir, geminin değerlerini göstermez. Değerler gemi profilindedir.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez. Sayfa uyum hükmü vermez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
