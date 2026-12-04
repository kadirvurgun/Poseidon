---
key: safety-performance
title: Emniyet performansı
roles: [DPA / HSEQ]
permissions: [hse.safety_event.read]
related: [fleet-risk-clusters, fleet-learning, safety-events]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Seçtiğiniz dönemde gönderilen emniyet olaylarını ve aksiyonlarının durumunu, terminini ve etkililiğini gemi gemi listeler.

## Kim kullanır
- **DPA / HSEQ:** filodaki olayları ve geciken aksiyonları kayıt olarak izlemek için.

## Başlamadan önce
- Emniyet olayı okuma yetkisi (`hse.safety_event.read`) gerekir.
- Dönemi siz seçersiniz; en fazla 366 gün. Bitiş günü döneme dahil değildir.

## Adım adım
1. Başlangıç ve bitiş tarihini seçin.
2. **Göster** düğmesine basın.
3. **Ara** kutusuyla gemi veya olay bulun.
4. Referansa basıp olayı açın.

## Durumlar ne anlama gelir
- **Gecikmiş:** termini geçmiş açık aksiyon.
- **Etkililik:** bir kişinin kaydettiği değerlendirme; tamamlanma ile aynı şey değildir.
- **Bu üründe tutulmayanlar:** kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Sayı, oran, eğilim ve gemi karşılaştırması gösterilmez. Emniyet metrikleri için yayımlanmış bir gizlilik politikası yoktur; küçük sayılar bildiren kişiyi ele verebilir.
- Dönemde 500’den fazla olay varsa liste gösterilmez; dönemi kısaltın.
- Gizli bildirimler bu sayfada gösterilmez ve sayılmaz. Onları yalnız **Olaylar ve ramak kala** sayfasında yetkili kişiler görür.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
