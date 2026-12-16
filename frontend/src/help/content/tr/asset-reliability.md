---
key: asset-reliability
title: Varlık güvenilirliği
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read]
related: [technical-workspace, reliability-analytics, condition-monitoring, defects]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Her ekipmanın kimliğini, kritikliğini, son doğrulanmış bakımını, sonraki vadesini ve açık arızalarını listeler. Ekipman adına basınca açılan **ekipman ve bileşen kartı** tek ekipmanın bilgilerini, bakım planlarını, ölçüm noktalarını ve alt bileşenlerini toplar.

## Kim kullanır
- **Chief Engineer / Technical Superintendent:** ekipman bazında bakım ve arıza durumunu izlemek için.

## Başlamadan önce
- Ekipman okuma yetkisi (`equipment.read`) gerekir. Bakım, iş emri ve arıza sütunları kendi okuma yetkilerine bağlıdır.
- Sayfa yetki kapsamınızdaki bütün gemilerin kayıtlarıyla açılır; tek gemi için listenin üstündeki **Gemi** alanını kullanın.

## Adım adım
1. Ekipmanı listede bulun. Bir satır ya da **Görüntüle** kartını açar.
2. **Ara** kutusuna ekipman kodu, adı, üreticisi veya seri numarası yazın.
3. Ekipman adına basın; ekipman kartı açılır.
4. Kartta planları, ölçüm noktalarını ve bileşenleri inceleyin.
5. Düzenlemek için **Kaynak kaydı aç** ile ekipman hiyerarşisine gidin.
6. Ekipman hiyerarşisinde parça numarası, arıza sonucu, yedeklilik, bakım stratejisi, garanti, yedek parça grubu, çizim ve el kitabını girin. Çizimi, el kitabını ve sorumlu rolü adıyla seçin.

## Durumlar ne anlama gelir
- **Son bakım:** bağımsız doğrulanmış en yeni işin beyan edilen bitiş tarihi. Tarih beyan edilmediyse **Kaydedilmedi** yazar.
- **Kritiklik bilinmiyor:** ekipman kritikliği beyan edilmemiş.
- **Kondisyon:** ölçüm noktalarının en kötü güncel değeri. Bir değer eksik, eski veya onaylı sınırı yoksa **Bilinmiyor** kalır.
- **Servise dönüş doğrulaması:** bu ekipmandaki bir arızanın en yeni servise dönüş kararı. Kaydedildiği gibi gösterilir; burada karar verilmez.
- **Bu üründe tutulmayanlar:** kaynak analizde geçen ama kaydı veya bağlı kaynağı olmayan alanlar. Değerleri bilinmiyor; boş veya sıfır değildir.

## Yapamazsınız / dikkat
- Güvenilirlik puanı üretilmez.
- Bir gemide 2000’den fazla ölçüm noktası varsa durum burada hesaplanmaz ve bilinmiyor olarak kalır.
- Yedeklilik, strateji ve diğer bilgiler bir kişinin beyanıdır. Tam yedeklilik hiçbir engeli kaldırmaz ve ekipmanı serbest bırakmaz.

## Sorun olursa
- **Kayıt yüklenemedi:** bağlantıyı kontrol edip **Yeniden yükle** düğmesini kullanın.
- **Bu işlem veya kayıt için sunucu yetkiniz yok:** rol ve gemi bağlamınızı kontrol edin; gerekirse kiracı yöneticisine başvurun.
- **Uygulama hatası:** Correlation ID, ekran, zaman ve adımlarla destek ekibine bildirin.

## İlgili sayfalar
