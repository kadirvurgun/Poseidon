---
key: permission-matrix
title: Yetki matrisi ve gruplar
roles: [Tenant Admin]
permissions: [membership.read]
related: [user-admin, system-lookups]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Rollerin modül bazında erişimini gösterir ve şirketinizin kendi rollerini taslak olarak hazırlamanızı sağlar. Ayrıca her ürün paketindeki etkin kişi sayısını ve oturum güvenliğinin (MFA) nerede yönetildiğini salt okunur gösterir. Sekmeler: **Yetki matrisi**, **Kullanıcı grupları**, **Oturum güvenliği (MFA)**.

## Kim kullanır
- **Kiracı yöneticisi:** kimin neye erişebildiğini gözden geçirmek için.

## Başlamadan önce
- Kiracı genelinde `membership.read` yetkisi gerekir. Rol taslağı hazırlamak, yayınlamak ve rol atamak ayrı yetkilerdir.

## Adım adım
1. **Yetki matrisi** sekmesinde bir rolü açıp modül seviyelerini görün. **Yeni** ile şirket rolü hazırlayın, **Düzenle** ile taslağını değiştirin; taslağı başka bir kişi yayınlar.
2. **Kullanıcı grupları** sekmesinde paketlerin etkin üye sayısını okuyun; açılan kayıttaki üye düğmesi kullanıcı yönetimini açar.
3. **Oturum güvenliği** sekmesinde MFA'nın nerede yönetildiğini okuyun.

## Durumlar ne anlama gelir
- **Okuma / Kayıt / Karar / Yok:** paketin modüldeki en yüksek erişimi.
- **Bu üründe bilinmiyor:** kişilerin MFA durumu bu ürüne gelmez; açık veya kapalı sayılmaz.

## Yapamazsınız / dikkat
- Sistem rolleri ürünle gelir; değiştirilemez ve silinemez. Yayınlanmış rol de silinmez: atamalar ve geçmiş ona bağlıdır. Yayınlanmamış taslak atılabilir.
- Kendi hazırladığınız taslağı yayınlayamaz, kendinizde olmayan bir yetkiyi role veremezsiniz.
- MFA politikası kimlik sağlayıcıda yönetilir.

## Sorun olursa
- **Bu sayfa için yetkiniz yok:** kiracı yöneticinize başvurun.
- **Veriler okunamadı:** bağlantıyı kontrol edip yeniden deneyin.

## İlgili sayfalar
