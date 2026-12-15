---
key: vessel-registry
title: Gemiler ve römorkörler
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [fleet, companies, tenant-configuration]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Şirketinizin gemilerini ve römorkörlerini tanımladığınız ana veri sayfasıdır. Ürünü kullanmaya başlarken filonuzu buradan eklersiniz; yanlış eklenen ve hiç kullanılmamış gemiyi siler, kullanımdan kalkan gemiyi pasife alırsınız.

## Kim kullanır
- **Kiracı yöneticisi / filo yöneticisi:** yeni gemi ve römorkör ekler, tanımı düzenler, pasife alır.
- **Gemi düzenleyicisi:** düzenleyebildiği gemilerin tescil bilgilerini (IMO numarası, MMSI, çağrı işareti, tonaj) kaydeder.
- **Diğer kullanıcılar:** listeyi görüntüler ve gemi bilgilerine bakar.

## Başlamadan önce
- Gemiyi bağlayacağınız şirket **Şirketler** sayfasında tanımlı olmalıdır.
- Yeni kayıt için kiracı genelinde dizin yönetim yetkisi gerekir; yetkiniz yoksa **Yeni** düğmesi görünmez.

## Adım adım
1. Liste tüm filoyu IMO numarası, MMSI ve çağrı işaretiyle gösterir. Arama kutusu kod, ad, IMO numarası, MMSI ve çağrı işareti içinde arar; **Sütun filtreleri** ile tür ve durum seçebilir, sütun başlığına tıklayarak sıralayabilirsiniz (henüz girilmemiş değerler sona dizilir).
2. **Yeni** ile kod, ad, tür (gemi/römorkör) ve şirket girip kaydedin.
3. Kayıt açıldığında **Tescil bilgilerini düzenle** ile IMO numarası, MMSI, çağrı işareti, bağlama limanı, inşa yılı, GT, NT, DWT ve römorkörde çekme gücü formunu açın. Tüm alanlar isteğe bağlıdır; bilinmeyeni boş bırakın. **Gemi bilgilerini düzenle** bağlantısı mevzuat profilini açar; uygulanabilirlikte kullanılan IMO, bayrak, tip, klas ve tonaj orada kaynağıyla girilir.
4. Satırı açarak veya satır menüsünden **Görüntüle** ile kaydı açın; **Düzenle** ile kod ve adı değiştirin. Kayıt sayfasındaki **Kimlik geçmişi** bölümünde ad, bayrak, kayıtlı malik, işletmeci, MMSI ve çağrı işareti değişikliklerini geçerlilik tarihiyle ekleyin; kayıtlar silinmez, yanlış kayıt **Düzelt** ile gerekçeli yeni kayıtla geçersiz kılınır. Bu bilgiler beyandır; yaptırım taraması yapılandırılmadığı için tarama sonucu gösterilmez.
5. Satır menüsünde veya kayıt sayfasında **Pasifleştir** ile kullanımdan kalkan gemiyi gerekçe yazarak pasife alın; **Etkinleştir** ile geri alın. **Sil** yalnız hiçbir kaydın kullanmadığı gemiyi kalıcı olarak siler.
6. **Dışa aktar** listeyi CSV olarak indirir.

## Durumlar ne anlama gelir
- **Aktif:** gemi kullanımda.
- **Pasif:** gemi kullanımdan kalktı; kayıtları ve denetim izi korunur.
- **Gizli:** gemi bilgileri bir inşa dosyasına bağlı ve dosya okuma yetkiniz yok.
- **—:** bilgi henüz girilmedi veya bilinmiyor; "bilinmiyor" asla "yok" ya da 0 sayılmaz.
- **Mevzuat profilinde farklı IMO numarası:** tescil bilgisi ile profil uyuşmuyor; hangisinin doğru olduğunu kontrol edin. Hiçbiri otomatik değiştirilmez.

## Yapamazsınız / dikkat
- Bir kaydın (görev, sertifika, iş, personel ataması gibi) kullandığı gemi silinemez; pasife alınır. Silme işlem geçmişine yazılır.
- Tür (gemi/römorkör) kayıttan sonra değiştirilemez.
- Kontrol hanesi tutmayan IMO numarası kabul edilmez; bir IMO numarası şirketinizde yalnız bir gemiye ait olabilir.
- Tescil bilgileri beyan edilen değerlerdir, doğrulanmış kanıt değildir: uygulanabilirlik mevzuat profilini, römorkör planlaması ölçülmüş çekme gücünü kullanır.

## Sorun olursa
- **Kayıt başka biri tarafından değiştirildi:** sayfayı yenileyip yeniden deneyin.
- **Bu işlem için yetkiniz yok:** kiracı yöneticinize başvurun.
- **IMO numarasının kontrol hanesi tutmuyor:** numarayı sertifikayla karşılaştırın; çoğunlukla yazım hatasıdır.
- **Bu IMO numarası başka bir gemide kayıtlı:** arama kutusuyla o gemiyi bulun ve hatalı kaydı düzeltin.

## İlgili sayfalar
