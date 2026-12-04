---
key: operational-control-library
title: Operasyonel kontroller
roles: [Regulatory / Assurance, DPA / HSEQ, Master]
permissions: [regulatory.draft.read, applicability.read, control.read, evidence.read, file.read]
related: [verification-gates, compliance-workspace, evidence-quality, regulatory-trace]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfa, bir gemide kullanılan tüm kontrolleri listeler: sahibi, sıklığı, bağlı kanıtı ve kayıtlı doğrulaması.

## Kim kullanır
- **Regulatory / Assurance:** sahibi veya kanıtı olmayan kontrolleri bulmak için.
- **DPA / HSEQ ve Master:** geminin hangi kontrolleri kullandığını okumak için.

## Başlamadan önce
- Gereksinim ve kaynak okuma yetkisi (`regulatory.draft.read`) gerekir.
- Gemi verisi için `applicability.read`, `control.read`, `evidence.read` ve `file.read` yetkileri de gerekir.

## Adım adım
1. Sayfayı açın ve bir gemi seçin.
2. Her kontrolün durumuna, sahibine ve sıklığına bakın.
3. Bağlı kanıtı olmayan kontrolleri bulun.
4. Her gereksinimde neyin eksik olduğunu görmek için doğrulama adımları sayfasını açın.

## Durumlar ne anlama gelir
- **Taslak / İncelemede / Onaylandı / Yayımlandı / Kullanımdan kaldırıldı:** kontrolün kayıtlı adımıdır.
- **Bir kişi doğruladı:** bir kişi geçerli bir doğrulama kaydetmiştir. Otorite onayı değildir.

## Yapamazsınız / dikkat
- Kontrol, bağlı gereksinim olmadan da listede olabilir. Liste, kontrolün yeterli olduğunu göstermez.
- Eksik veya bilinmeyen değer uyumlu anlamına gelmez. Sayfa uyum hükmü vermez.
- Sayfa yalnız okur. Hiçbir kaydı değiştirmez ve yetki vermez.

## Sorun olursa
- **Veriler okunamadı:** bağlantıyı kontrol edip **Yeniden dene** düğmesine basın.
- **Bu veri için yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun (13.03 §10).
- **Bu görünümde kayıt yok:** filtreleri temizleyin. Liste yine boşsa kayıt henüz girilmemiştir.

## İlgili sayfalar
