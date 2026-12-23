---
key: management-review
title: Yönetim gözden geçirmesi
roles: [DPA, Regulatory / Assurance, Technical Superintendent]
permissions: [governance.read, governance.attendance.read, governance.review.write, governance.review.approve]
related: [tenant-configuration, management-governance, management-of-change, industry-assurance]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketin yönetim gözden geçirmesini planlamak ve toplantıda **gerçekten olanları** kaydetmek için kullanılır: gündem, bağlı kayıtlar, katılım ve tutanak.

**Onay, şirketin üç kuralına göre verilir:** gündem ve katılım, kimlerin onaylayabileceği ve bağımsızlık. Kurallar **Parametreler ve sistem tanımları** sayfasının **Şirket kuralları** sekmesindedir. Üçü de onaylanana kadar yalnız hazırlık ve kayıt yapabilirsiniz. Kararlar ve taahhütler **Yönetim kararları ve takip** sayfasındadır. İki sayfa aynı kaydı gösterir.

## Kim kullanır
- **DPA:** gözden geçirmeyi hazırlar ve toplantıyı kaydeder (`governance.review.write`).
- **Regulatory / Assurance ve Technical Superintendent:** planı ve tutanağı okur (`governance.read`).
- **Onaylayan:** plana ve tutanağa karar verir (`governance.review.approve`); şirket kuralında da adı veya rolü geçmelidir.
- Katılanları görmek ve kaydetmek için ayrı yetki gerekir (`governance.attendance.read`).

## Başlamadan önce
- Yetkiniz şirketin bütün gemilerini kapsamalıdır. Yalnız bir gemiye yetkili hesap bu sayfayı açamaz.
- Gündeme yalnız kendi ekranında okuyabildiğiniz doküman, denetim, bulgu, risk değerlendirmesi ve değişiklik kayıtlarını bağlayabilirsiniz.

## Adım adım
1. **Yeni gözden geçirme** düğmesine basın. Şirketi, numarayı, türü, başlığı ve dönemi girin. Olağanüstü gözden geçirme için gerekçe de yazın.
2. Plan bölümünde **Taslağı düzenle** düğmesine basın. Toplantı zamanını, başkanı, katılımcıları ve gündem maddelerini girin.
3. Zorunlu maddeleri **Zorunlu gündem maddesi** düğmeleriyle ekleyin; bunlar şirket kuralından gelir. Her gündem maddesine sorumlu kişiyi, beklenen çıktıyı ve ilgili kayıtları ekleyin. Bilmediğiniz alanı boş bırakabilirsiniz.
4. Planın altında **İncelemeye gönder** adımını seçip gerekçe yazın. Başka bir kişi **Karar ver** adımını seçer ve sonucu kaydeder.
5. Toplantı başlayınca **Toplantıyı başlat** düğmesine basın. Gerçek saati, yeri ve nedeni yazın.
6. **Katılım ekle** ve **Not ekle** ile katılanları ve görüşmeleri kaydedin.
7. **Toplantıyı bitir** düğmesine basın ve sonucu seçin.
8. Tutanağı doldurup gönderin. Tutanak yalnız biten bir toplantıdan sonra açılır ve onaylı plan ister. Tutanağa başka bir kişi karar verir.
9. Bütün kararlar sonuca bağlanınca ve açık taahhüt kalmayınca gözden geçirmeyi kapatın. **Yeniden aç** yeni bir dönem başlatır.

## Durumlar ne anlama gelir
- **Taslak:** toplantı kaydı yoktur. Kayıt bir gerekçe ile iptal edilebilir.
- **Planlandı:** planı başka bir kişi onayladı.
- **Sürüyor:** en az bir toplantı kaydedildi. Kayıt artık iptal edilemez.
- **İptal edildi:** plan bırakıldı. Plan yeniden hazırlanabilir; iptal kaydı geçmişte kalır.
- **Tutanak incelemede:** tutanak başka bir kişinin kararını bekliyor.
- **Takip:** tutanak onaylandı ve en az bir taahhüt açık.
- **Şirketçe tanımlı:** kuralı ve sürümünü gösterir. Sürümler, ilk metin gönderildiğinde sabitlenir.
- **Kesin saat bilinmiyor:** saat boş bırakıldı. Sistem yerine kayıt saatini yazmaz.

## Yapamazsınız / dikkat
- Toplantı kaydı silinemez ve değiştirilemez. **Düzelt** yeni bir kayıt ekler; özgün kayıt görünür kalır.
- Emniyet raporları, soruşturmalar ve aksiyonları buraya bağlanamaz ve sayılmaz.
- Yetkinizin dışındaki bağlı kayıtlar gösterilmez. Bu kayıtların bulunduğu gündem maddesini kaldıramazsınız.
- Herhangi bir sürümünü yazdığınız veya gönderdiğiniz metne karar veremezsiniz. Katılım kaydeden kişi tutanağı onaylayamaz. Herhangi bir metni yazan veya gönderen kişi incelemeyi kapatamaz.
- Kuralları şirket tanımlar. Bunlar uzman onayı veya mevzuata uygunluk kanıtı değildir.

## Sorun olursa
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın, sonra değişikliğinizi tekrar girin.
- **Saat, toplantının başlangıcı ile bitişi arasına uymuyor:** girdiğiniz saatin UTC olduğunu kontrol edin.
- **Yetkiniz yok:** rolünüzü kontrol edin; gerekirse kiracı yöneticisine başvurun.

## İlgili sayfalar
