---
key: workflow-engine
title: İş akışı ve onaylar
roles: [Tenant Admin, Support / Engineering]
permissions: [workflow.read, workflow.draft, workflow.approve]
related: [connector-catalog, integration-mapping, tenant-configuration, user-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bugün hangi kayda kimin karar verdiğini ve hangi kayıtların karar beklediğini görmek için kullanılır. Ayrıca bir iş akışı tanımı yazabilir ve metni başka bir kişiye onaylatabilirsiniz.

**Hiçbir tanım çalışmaz.** Her modül kendi kurallarını korur. Onaylı bir tanım hiçbir kararı değiştirmez, başlatmaz veya atlatmaz.

## Kim kullanır
- **Okuyan** (`workflow.read`): onay adımlarını ve bekleyen kayıtları görür.
- **Yazan** (`workflow.draft`): tanımı yazar.
- **Onaylayan** (`workflow.approve`): metni okur ve karar verir.

Bu izinler başlangıçta hiçbir rolde yoktur. Hesapları yöneten kişi verir.

## Başlamadan önce
- Yalnız okuma izniniz olan kayıt türlerini görürsünüz. Bu sayfa ek erişim vermez.
- Tanımları görmek için yetkiniz şirketin bütün gemilerini kapsamalıdır.
- Yazmadan önce risk düzeyini, sorumluyu ve her ek karar için kişileri belirleyin.

## Adım adım
1. **Bugünkü onay adımları** listesinde bir kayıt türünü açın. Kimin karar verebildiğini, kimin veremediğini ve önce neyin gerektiğini okuyun.
2. Listeden bekleyen bir kaydı açın. Kararı burada değil, modülün sayfasında verin.
3. **Yeni iş akışı tanımı** düğmesine basın. Kayıt türünü seçin, kısa kodu ve adı girin, **Taslağı kaydet** düğmesine basın. Taslak, modülün bugünkü adımlarını içerir.
4. **Taslağı düzenle** düğmesine basın. Risk düzeyini ve sorumluyu girin.
5. **Adım türü** alanında **Ek karar** seçin ve **Adım ekle** düğmesine basın. Kişi sayısını girin ve adı belirlenen kişileri işaretleyin.
6. Adımı **Çıkış ekle** ile bağlayın. Önceki adımın çıkışını da yeni adıma gidecek şekilde değiştirin.
7. **Taslağı kaydet** düğmesine basın ve **Engelleyen maddeler** listesindeki eksikleri düzeltin.
8. **Örnek girdiyle dene** bölümüne uydurma değer ve kişi girin, **Denetle** düğmesine basın.
9. **İncelemeye gönder** düğmesine basın. Başka bir kişi gerekçe yazar ve **Metni onayla**, **İade et** veya **Reddet** düğmesine basar.

## Durumlar ne anlama gelir
- **Metin onaylandı:** ikinci bir kişi metni uygun buldu. Hiçbir şey başlatılmadı.
- **Çalışmıyor:** onaydan sonra da her zaman bu yazar.
- **Yalnız modülün sayfasında gösterilir:** bekleyen kayıtlar burada sayılmaz.
- **Kaynak okunamadı:** sayı bilinmiyor. Sıfır demek değildir.
- Örnekte **Durdu:** bir değer boş veya okunamıyor ya da bir kişi iki kez karar verecekti.

## Yapamazsınız / dikkat
- Burada tanım başlatılamaz, kişiye iş verilemez ve kayda karar verilemez.
- Modülün bir adımı çıkarılamaz, atlanamaz, tekrarlanamaz ve yeri değiştirilemez. Böyle bir metin incelemeye gönderilemez.
- Hatırlatma, üst kişiye bildirme ve süre ayarlanamaz. Üründe iş günü takvimi yoktur. Vekâlet, kullanıcılar sayfasında verilir.
- Tanımın herhangi bir sürümünü yazan kişi, sonraki sürümler dahil karar veremez.
- Gizli emniyet bildirimleri ve soruşturmaları burada hiç görünmez ve sayılmaz.
- Listede ürünün bütün kararları yoktur; örneğin kontrollü belge, iş emri ve yeterlilik kararları yoktur.

## Sorun olursa
- **Onaya giden bir yol modülün bir adımını atlıyor:** çıkışları yeniden bağlayın; onaylı bitişe giden her yol bu adımdan geçmelidir.
- **Yüksek veya kritik risk düzeyinde herkes onaylamalı:** en az sayı yerine **Herkes** seçin.
- **Seçilen kişinin geçerli bir hesabı yok:** hesap sona ermiştir. Başka bir kişi seçin.
- **Bu kayıt başka yerde değişti:** **Yeniden yükle** düğmesine basın, sonra değişikliğinizi tekrar girin.

## İlgili sayfalar
