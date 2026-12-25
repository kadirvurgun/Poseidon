---
key: workflow-engine
title: İş akışı ve onaylar
roles: [Tenant Admin, Support / Engineering]
permissions: [workflow.read, workflow.draft, workflow.approve, workflow.publish, workflow.start, workflow.operate, workflow.task.decide]
related: [connector-catalog, integration-mapping, tenant-configuration, user-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Sayfa iki sekmeyle açılır:
- **Bekleyen onaylar:** karar bekleyen kayıtların listesi (kayıt, modül, gemi, beklenen karar, bekleme süresi). **Görüntüle** kaydı kendi modülünde açar.
- **İş akışı tanımları:** yazılı tanımların listesi. **Yeni**, **Görüntüle**, **Düzenle** (yalnız taslak veya geri gönderilmiş tanım) ve **Sil / Pasifleştir** buradadır. Hiç gönderilmemiş ilk taslak silinebilir; geçmişi korunur. Pasif tanımlar **Pasif tanımları göster** ile görünür.

Bugün hangi kayda kimin karar verdiğini görmek için kullanılır. Ayrıca bir iş akışı yazabilir, onaylatıp yayımlayabilir ve gerçek bir kayıt için çalıştırabilirsiniz. Çalışma, kişilere görev verir ve süreleri izler.

**Modül kendi kurallarını korur.** Kaydın kararı her zaman modülün kendi sayfasında verilir. Çalışma bu kararı okur, kendisi karar vermez.

## Kim kullanır
- **Okuyan** (`workflow.read`): adımları, çalışmaları ve kendi görevlerini görür.
- **Yazan** (`workflow.draft`): tanımları, çalışma takvimini ve onaylayan listesini yazar.
- **Onaylayan** (`workflow.approve`): bu metinleri onaylar.
- **Yayımlayan** (`workflow.publish`): onaylı sürümü kullanıma alır.
- **Başlatan** (`workflow.start`): bekleyen bir kayıt için çalışma başlatır.
- **Sorumlu** (`workflow.operate`): başka kişi görevlendirir ve çalışmayı iptal eder.
- **Karar veren** (`workflow.task.decide`): ek kararları verir.

Bu izinler başlangıçta hiçbir rolde yoktur. Hesapları yöneten kişi verir.

## Başlamadan önce
- Yalnız okuma izniniz olan kayıt türlerini ve gemileri görürsünüz. Bu sayfa ek erişim vermez.
- Tanımları ve ayarları görmek için yetkiniz şirketin bütün gemilerini kapsamalıdır.
- En az üç hesap gerekir: yazan, onaylayan ve kayda karar veren kişi.

## Adım adım
**Şirketin ayarlarını girin**
1. **Çalışma takvimi ve onaylayanlar** bölümünü açın. **Yeni** düğmesine basın, şirketi ve **Çalışma takvimi** seçeneğini seçip **Yeni ayar** ile kaydedin.
2. **Taslağı düzenle** düğmesine basın. Adı, saat dilimini, çalışma saatlerini ve tatilleri girin. **Taslağı kaydet** düğmesine basın ve örnekleri okuyun.
3. **İncelemeye gönder** düğmesine basın. Başka bir kişi **Ayarı onayla** düğmesine basar.
4. Aynı işlemi kayıt türünün **Onaylayanlar** ayarı için yapın. Modülün her adımı için kişileri seçin ve süreleri girin.

**İş akışını yazın ve yayımlayın**
1. **Bugünkü onay adımları** bölümünü açın ve **Yeni** düğmesine basın. Taslak, modülün bugünkü adımlarını içerir.
2. **Taslağı düzenle** düğmesine basın. Risk düzeyini ve sorumluyu girin. Gerekiyorsa **Ek karar** ekleyin ve kişileri belirleyin.
3. **İncelemeye gönder** düğmesine basın. Başka bir kişi **Metni onayla** düğmesine basar.
4. Metni yazmamış bir kişi **Onaylı sürümü yayımla** düğmesine basar.

**Çalıştırın**
1. **Çalışmalar** bölümünü açın. Kayıt türünü ve kaydı seçin, **Çalışma başlat** düğmesine basın.
2. Her kişi görevini **Görevlerim** bölümünde ve mobil görev merkezinde bulur.
3. Ek karar için çalışmayı açın, gerekçeyi yazın ve kararın düğmesine basın.
4. Modülün adımı için **Kaydı aç** düğmesine basın ve kararı orada verin. Çalışma kararı yaklaşık bir dakika sonra okur. **Kaydı şimdi denetle** düğmesi bunu hemen yapar.

## Durumlar ne anlama gelir
- **Metin onaylandı:** ikinci bir kişi metni uygun buldu. Metin yalnız yayımlandıktan sonra kullanılır.
- **Sürüyor:** bir kişinin açık görevi vardır.
- **Engellendi:** çalışma ilerleyemiyor. Nedeni yanında yazar. Kayıt durmaz.
- **Süresi yaklaşıyor, Süresi geçti, Süresi geçti, üst kişiye iletildi:** her okumada çalışma takviminden hesaplanır.
- **Modül, iş akışının tüm adımları bitmeden karar verdi:** modülün kararı geçerlidir. İş akışının bir ek kararı eksiktir.
- **Kaynak okunamadı:** sayı bilinmiyor. Sıfır demek değildir.

## Yapamazsınız / dikkat
- Çalışma bir kaydı onaylayamaz. Sürenin dolması veya bir kişinin yokluğu onay sayılmaz.
- Modülün bir adımı çıkarılamaz, atlanamaz, tekrarlanamaz ve yeri değiştirilemez.
- Metnin veya ayarın yeni sürümü açık bir çalışmayı değiştirmez. Çalışma kullandığı sürümleri gösterir.
- Metni yazan veya gönderen kişi onu onaylayamaz ve yayımlayamaz. Kaydı yazan kişi o kaydın adımını alamaz. Kaydı yazan kişi sorumlu olsa bile çalışmayı iptal edemez ve kişi görevlendiremez.
- Bir kişi bir çalışmada yalnız bir ek karar verir.
- Biten çalışma aynı gönderim için yeniden başlatılamaz. İptal edilen çalışma yalnızca hiç oy verilmediyse yeniden başlatılabilir. Oy verildiyse kararı modülün sayfasında verin veya kaydı yeniden gönderin.
- Hatırlatmalar sayfalarda gösterilir. Ürün bunlar için e-posta göndermez.
- Gizli emniyet bildirimleri ve soruşturmaları burada hiç görünmez ve sayılmaz.

## Sorun olursa
- **Şirketin onaylı çalışma takvimi yok:** takvimi girin ve onaylatın.
- **Bir kişide modülün yetkisi yok:** başka bir kişi seçin veya hesapları yöneten kişiye başvurun.
- **Bu adımı alabilecek yeterli kişi yok:** sorumlu kişi gerekçe yazar ve başka birini görevlendirir. Listede yalnızca onaylı metinlerde adı geçen kişiler vardır. Liste boşsa çalışmayı iptal edin ve yeni bir onaylayan listesi onaylatın.
- **Kayıt başlangıçtan sonra değişti veya geri çekildi:** çalışmayı iptal edin. Kaydı yeniden gönderin ve yeni çalışma başlatın.
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın, sonra değişikliğinizi tekrar girin.

## İlgili sayfalar
