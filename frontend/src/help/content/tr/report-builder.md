---
key: report-builder
title: Rapor tasarımcısı
roles: [Shore Operations, Technical Superintendent, DPA / HSEQ]
permissions: [directory.read, reporting.run.export, config.draft]
related: [analytics-reports, metric-catalog]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Hazır raporları veri kaynağı olarak kullanıp kendi raporunuzu oluşturur, kaydeder, rolle paylaşır ve düzenli çalıştırır. Sekmeler: **Rapor oluştur**, **Kayıtlı raporlar**, **Zamanlama ve hazır raporlar**.

## Kim kullanır
- **Ofis ve gemi yöneticileri:** sık kullandıkları listeleri kaydetmek için.
- **Kiracı yöneticisi:** raporları rollerle paylaşmak için.

## Başlamadan önce
- Rapor oluşturmak için `directory.read` ve veri kaynağının okuma yetkisi gerekir.
- İndirme için `reporting.run.export`, paylaşmak için `config.draft` gerekir.

## Adım adım
1. **Rapor oluştur** sekmesinde veri kaynağını seçin.
2. Sütunları işaretleyin; isterseniz gemi, dönem ve gruplama seçin.
3. Rapor adını yazın; yetkiniz varsa rolleri seçin ve **Raporu kaydet** düğmesine basın.
4. **Kayıtlı raporlar** sekmesinde raporu açın, CSV veya Excel indirin ya da hazır raporlara kaydedin.
5. **Zamanlama ve hazır raporlar** sekmesinde sıklık ve saati (UTC) girip kaydedin; vadesi gelen çalıştırmaları üretin.

## Durumlar ne anlama gelir
- **Bilinmiyor:** alan kayıtlı değil; sıfır veya boş sayılmaz.
- **Erişim gerekli:** alan var ama okuma yetkiniz yok.
- **Kaynak kullanılamıyor:** veri kaynağını okuma yetkiniz yok.
- **Hazır:** çalıştırma kaydedildi; açıp sonucu görebilirsiniz.

## Yapamazsınız / dikkat
- Rapor yalnız sizin görme yetkiniz olan kayıtları içerir; paylaşılan raporda da her alıcı kendi yetkisi kadarını görür.
- E-posta dağıtımı bu ortamda kapalıdır; zamanlanmış raporlar uygulama içindeki hazır raporlar kutusuna düşer.
- Satır sınırını aşan rapor kısaltılmaz, reddedilir.

## Sorun olursa
- **Rapor satır sınırını aşıyor:** gemiyi veya dönemi daraltın.
- **Paylaşmak için yetki gerekir:** kiracı yöneticinize başvurun.
- **Veriler okunamadı:** bağlantıyı kontrol edip yeniden deneyin.

## İlgili sayfalar
