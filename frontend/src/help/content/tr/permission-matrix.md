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
Rol paketlerinin modül bazında erişimini, her paketteki etkin kişi sayısını ve oturum güvenliğinin (MFA) nerede yönetildiğini salt okunur gösterir. Sekmeler: **Yetki matrisi**, **Kullanıcı grupları**, **Oturum güvenliği (MFA)**.

## Kim kullanır
- **Kiracı yöneticisi:** kimin neye erişebildiğini gözden geçirmek için.

## Başlamadan önce
- Kiracı genelinde `membership.read` yetkisi gerekir.

## Adım adım
1. **Yetki matrisi** sekmesinde bir hücreyi seçip o paketin modüldeki yetki türlerini görün.
2. **Kullanıcı grupları** sekmesinde paketlerin etkin üye sayısını okuyun; paket adı kullanıcı yönetimini açar.
3. **Oturum güvenliği** sekmesinde MFA'nın nerede yönetildiğini okuyun.

## Durumlar ne anlama gelir
- **Okuma / Kayıt / Karar / Yok:** paketin modüldeki en yüksek erişimi.
- **Bu üründe bilinmiyor:** kişilerin MFA durumu bu ürüne gelmez; açık veya kapalı sayılmaz.

## Yapamazsınız / dikkat
- Bu sayfa yetki vermez ve grup oluşturmaz; paketler kullanıcı yönetiminde verilir.
- MFA politikası kimlik sağlayıcıda yönetilir.

## Sorun olursa
- **Bu sayfa için yetkiniz yok:** kiracı yöneticinize başvurun.
- **Veriler okunamadı:** bağlantıyı kontrol edip yeniden deneyin.

## İlgili sayfalar
