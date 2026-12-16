---
key: safety-intelligence
title: Emniyet kontrol durumu
roles: [DPA / HSEQ, Master]
permissions: [control.read, evidence.read, file.read, applicability.read]
related: [fleet-control-tower, fleet, requirements]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bir geminin emniyet kontrollerini, dayandığı gereksinimi, kanıt kuralını ve doğrulama durumunu gösterir.

## Kim kullanır
- **DPA / HSEQ ve kaptan:** hangi kontrolün doğrulandığını ve neyin eksik olduğunu görmek için.

## Başlamadan önce
- Kontrol, kanıt, dosya ve uygulanabilirlik okuma yetkilerinin tamamı gerekir.
- Sayfa yetki kapsamınızdaki bütün gemilerin kontrol durumuyla açılır; tek gemiyi görmek için gemiyi seçin.

## Adım adım
1. Gerekirse tek gemiye daraltın.
2. Bir satıra basın; kontrol ve bağlı gereksinimi listenin yanında açılır.
3. **Eksik veri** sütunundaki kodları inceleyin.
4. Düzeltme için **Filo** menüsünden gemiyi açıp kontrol kaydına gidin.

## Durumlar ne anlama gelir
- **Doğrulandı:** bir kişi doğrulama kaydetti ve süresi geçmedi.
- **İnceleme gerekli:** doğrulama var ama süresi doldu veya kaynak değişti.
- **Doğrulanmadı:** doğrulama kaydı yok.
- **Doğrulama tarihi ve Doğrulayan:** son kayıtlı doğrulama; yeniden inceleme gerektiğinde de gösterilir.
- **Beyan edilen geçerlilik:** kullanıcının girdiği tarihlerden gelir.

## Yapamazsınız / dikkat
- Doğrulandı, kontrolün etkili olduğu veya gereksinimin karşılandığı anlamına gelmez.
- Uygulanabilirlik kararı ve liman maruziyeti bu listede tutulmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
