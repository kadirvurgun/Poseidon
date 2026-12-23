---
key: technical-workspace
title: Teknik hazırlık
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read]
related: [asset-reliability, pms-command-center, work-order-center, defects]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Teknik hazırlık, seçili geminin bakım istisnalarını ve ekipman listesini tek sayfada gösterir. Üst bölüm PMS komuta merkezinin aynı istisna bölümleridir; alt bölüm her ekipmanın son bakımını, sonraki vadesini ve açık arızalarını gösterir. Sayfa birleşik bir hazırlık sonucu üretmez.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** geminin teknik durumunu kaynak kayıtlarıyla görmek için.

## Başlamadan önce
- Sayfa için ekipman okuma yetkisi (`equipment.read`) gerekir. Her bölüm ayrıca kendi modülünün okuma yetkisine bağlıdır.
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.

## Adım adım
1. Listeden gemiyi seçin.
2. İstisna bölümlerini okuyun; bir kalemde **Neden** bölümünü açın.
3. Ekipman listesinde **Ara** kutusuyla ekipmanı bulun.
4. Ekipman adına basarak ekipman kartını açın.
5. Arıza numarasına basarak arıza kaydına gidin.

## Durumlar ne anlama gelir
- **Erişim gerekli: gösterilmiyor:** bu kaynak için yetkiniz yok; sayı gösterilmez.
- **İnceleme gerekli:** bakım vadesi hesaplanamadı; neden kodu yanında yazar.
- **Ekipman durumu — Taslak / Aktif / Pasif:** ekipman hiyerarşisi sayfasında (Teknik › Ekipman) her ekipmanın yaşam döngüsü gösterilir. **Taslak** henüz kullanımda değildir ve hiçbir zaman yeşil/aktif gösterilmez; kodu ve adı girilince **Aktif et** ile aktif olur. **Pasife al** ve **Yeniden aktif et** 3–500 karakterlik gerekçe ister. Pasif ekipman silinmez; geçmişi, planları ve kayıtlarıyla listede kalır. Her değişiklik yeni bir revizyon ve işlem geçmişi kaydı oluşturur. **Ekipman durumu** filtresiyle ekipmanları duruma göre listeleyebilirsiniz.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Sayfa yalnız okur; hiçbir kaydı değiştirmez.
- Sayfa uygunluk veya emniyet kararı vermez.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
