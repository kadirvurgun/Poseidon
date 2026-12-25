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
5. **Zamanlama ve hazır raporlar** sekmesinde sıklık ve saati (UTC) girip kaydedin; vadesi gelen çalıştırmaları üretin. Sunucu da vadesi gelen zamanlamaları güncel yetkilerinizle kendiliğinden üretir.
6. İsterseniz zamanlamada **Hazır olunca bana e-posta gönder** kutusunu işaretleyin. Bildirim yalnız kendi doğrulanmış giriş e-postanıza gider: rapor adı, saat, satır sayısı ve bağlantı; rapor satırları gönderilmez.
7. Kayıtlı bir raporda gruplama seçtiyseniz sonucu **Grafik** ile çubuk olarak, **Tablo** ile tablo olarak görün.

## Durumlar ne anlama gelir
- **Bilinmiyor:** alan kayıtlı değil; sıfır veya boş sayılmaz.
- **Erişim gerekli:** alan var ama okuma yetkiniz yok.
- **Kaynak kullanılamıyor:** veri kaynağını okuma yetkiniz yok.
- **Hazır:** çalıştırma kaydedildi; açıp sonucu görebilirsiniz.
- **E-posta: Gönderiliyor / Gönderildi / Gönderilemedi / E-posta yapılandırılmamış:** hazır raporun e-posta bildiriminin kayıtlı durumu. Gönderilemediyse nedeni yanında yazar (örneğin doğrulanmış e-posta yok).
- **Zamanlama sahibinin artık geçerli bir hesabı yok:** sahibin hesabı kapandığı için rapor veri içermeden reddedildi.
- **Duraklatıldı (nedeni yazar):** sunucu zamanlamayı duraklattı; çünkü sahibinin etkin hesabı yok, veri kaynağı yetkisi kalmadı ya da e-posta gönderilirken doğrulanmış e-postası yok, veya rapor art arda birkaç kez üretilemedi (kaç kez olacağını şirket kuralı belirler; onaylı kural yoksa 5). Her hatadan sonra bir sonraki deneme daha geç yapılır. Sahibi **Yeniden başlat**'a basar (veya zamanlamayı açık olarak kaydeder); şirket kurallarını onaylayan bir kişi başkasının duraklatılan zamanlamasını **Sunucunun duraklattığı zamanlamalar** listesinden yeniden başlatabilir. Rapor yine sahibinin o anki yetkileriyle üretilir.
- Grafikte **Bilinmiyor** ve **Erişim gerekli** grupları ayrı çubuktur; sıfır sayılmaz.

## Yapamazsınız / dikkat
- Rapor yalnız sizin görme yetkiniz olan kayıtları içerir; paylaşılan raporda da her alıcı kendi yetkisi kadarını görür.
- E-posta alıcısı yazılamaz; yalnız kendi doğrulanmış giriş e-postanız kullanılır. E-posta gönderimi yapılandırılmamış ortamda zamanlanmış raporlar yalnız uygulama içindeki hazır raporlar kutusuna düşer.
- Zamanlanmış rapor her seferinde sahibinin o anki yetkileriyle üretilir; yetki kaldırılmışsa rapor reddedilir.
- Satır sınırını aşan rapor kısaltılmaz, reddedilir.

## Sorun olursa
- **Rapor satır sınırını aşıyor:** gemiyi veya dönemi daraltın.
- **Paylaşmak için yetki gerekir:** kiracı yöneticinize başvurun.
- **Veriler okunamadı:** bağlantıyı kontrol edip yeniden deneyin.

## İlgili sayfalar
