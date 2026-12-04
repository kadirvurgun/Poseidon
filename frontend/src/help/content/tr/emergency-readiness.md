---
key: emergency-readiness
title: Acil durum hazırlığı
roles: [Master, DPA / HSEQ, Chief Engineer]
permissions: [equipment.read, maintenance.read, defect.read]
related: [asset-reliability, defects, safety-command]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Kritik olarak kaydedilmiş ekipmanın son bakımını, sonraki vadesini ve açık arızalarını gösterir. Acil durum hazırlığının kayıtta olmayan bölümlerini de adıyla yazar.

## Kim kullanır
- **Kaptan, DPA / HSEQ ve Chief Engineer:** kritik ekipmanın kayıtlarını bir arada görmek için.

## Başlamadan önce
- Ekipman okuma yetkisi (`equipment.read`) gerekir.
- Önce bir gemi seçin. Gemi seçmeden sayfa yalnız gemi listesini gösterir.

## Adım adım
1. Gemiyi seçin.
2. Kritik ekipman listesini okuyun.
3. Ekipman adına basıp ekipman kartını açın.
4. Açık arızaya basıp arıza kaydına gidin.

## Durumlar ne anlama gelir
- **Kritikliği beyan edilmemiş ekipman uyarısı:** bu ekipmanlar listede yoktur ama kritik olabilir.
- **Bu üründe tutulmayanlar:** kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Bu sayfa geminin acil duruma hazır olup olmadığını söylemez.
- Senaryo, toplanma, talim ve iletişim kaydı bu üründe tutulmaz. Geminin kendi acil durum planını kullanın.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
