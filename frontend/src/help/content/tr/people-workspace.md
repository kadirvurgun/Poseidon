---
key: people-workspace
title: Personel ve organizasyon
roles: [Shore Operations, Tenant Admin]
permissions: [hr.person.read, hr.employment.read, hr.legal_entity.read, hr.organization.read, hr.leave.read, hr.absence.read, hr.leave.calendar.read, hr.contract.read, hr.transfer.read, hr.shift.roster.read, hr.shift.template.read, hr.contract.document.read, hr.rule.read, hr.shift.self]
related: [crew-assignments, companies, user-admin]
screenshots: []
reviewed: false
---
## Bu sayfa ne işe yarar
Bu sayfada temel İK kayıtları tutulur: kişiler, istihdam, şirketler, departmanlar ve her gemide beyan edilen pozisyonlar. **İzin** bölümünde izin talepleri, izin bakiyesi ve gerçek devamsızlık da tutulur. **Sözleşme ve değişiklikler** bölümünde sözleşmeler, ayrılışlar ve şirket geçişleri vardır. **Vardiyalar** bölümünde kara personelinin vardiya planları ve gerçek devam kayıtları bulunur. Sayfa şu soruyu yanıtlar: "Kim, hangi şirkette, ne zamandan beri, hangi birimde çalışıyor?" Her kişinin tek kaydı vardır. Geminin mürettebat listesindeki gemi adamı ile bu sayfadaki kişi aynı kayıttır.

## Kim kullanır
- **İK:** kişi, istihdam ve departman taslağı ekler, şirket bilgilerini düzeltir.
- **Kaydı hazırlayandan başka bir onaylayan:** kişiyi doğrular, istihdamı ve departmanı onaylar.
- **İK ve yetkili ikinci bir kişi:** biri izin talebini, bakiye girişini veya devamsızlığı hazırlar, diğeri karar verir.
- **Sözleşme, bitiş planı veya geçiş için:** kaydı hiç yazmamış ve değiştirmemiş kişiler karar verir. Şirket geçişi için bunlardan iki kişi gerekir.
- **Planlayan ve yetkili ikinci bir kişi:** biri vardiya şablonunu, planı ve devam kaydını hazırlar; diğeri onaylar, yayımlar veya doğrular.
- **Hesabı bağlanmış kişi:** yalnız kendi yayımlanmış vardiyalarını görür ve yanıtlar.
- Yetkisi olan diğer kullanıcılar yalnız okur.

## Başlamadan önce
- İK bilgileri şirketin tamamına aittir. Bu yüzden İK yetkilerine ek olarak kiracı genelinde erişim gerekir.
- Gördükleriniz yetkinize bağlıdır. Okuyamadığınız bölümde "Yetkinizle görünmez." yazar.
- İznin kendi yetkileri vardır. İstihdamı görmek izni görmek anlamına gelmez. Kimin olmadığını görmek de izin türünü veya nedenini göstermez.
- Sözleşmelerin ve şirket geçişlerinin de kendi yetkileri vardır. Bitiş planlarını istihdamı görebilen herkes görür.
- Vardiyaların da kendi yetkileri vardır. İzin, devamsızlık veya gemi görevlendirmesiyle çakışma, yalnız o kaydı görme yetkiniz varsa gösterilir.
- **Vardiyalarım** için ayrı yetki ve hesap ile kişi arasında onaylı bir bağ gerekir. Başka kimsenin devam kaydını veya devamsızlığını göstermez.
- Adlar şifreli saklanır ve yalnız mürettebat kimlik yetkisiyle görünür. Yetkiniz yoksa "Ad gizli" görürsünüz.
- Değişiklik için sunucu bağlantısı gerekir.

## Adım adım
1. **Kişiler** bölümünde ad veya sicil numarasıyla arayın ya da **Kişi türü**, **Kayıt durumu** ve **Şirket** ile süzün. Liste seçiminize göre hemen yenilenir. Satır menüsünde **Görüntüle**, kişiyi değiştirebiliyorsanız **Düzenle** bulunur. Arama metni adres çubuğunda tutulmaz.
2. Kişiyi açın. Kişi kartında tür, kayıt durumu, istihdam, atamalar, mürettebat kayıtları ve geçmiş görünür.
3. Listede olmayan birini eklemek için **Kişi ekle**'ye basın. Türü ve **Kaynak** alanını seçip **Taslağı kaydet**'e basın.
4. Yetkili başka bir kişi kaydı kontrol eder, gerekçe yazar ve **Kişi kaydını doğrula**'ya basar.
5. Kişi kartında **İstihdam ekle**'yi açın. Şirketi, sicil numarasını ve istihdam türünü girin. Saat dilimini ve başlangıcı yazıp **Taslağı kaydet**'e basın.
6. İstihdamı açın. Yetkili başka bir kişi gerekçe yazıp **Onayla**'ya basar. Sonradan bitirmek için 22-24. adımları izleyin.
7. **Organizasyon** bölümünde şirketi açın. Bilgilerini, resmî kayıt numaralarını ve şirket rollerini tamamlayın. **Etkinleştirme için eksik** satırı kalan bilgileri gösterir.
8. **Departmanlar** altında **Departman ekle**'ye basın, kod ve ad girin, gerekiyorsa üst departmanı seçin. Taslağı yetkili başka bir kişi onaylar.
9. **Pozisyonlar** bölümünde her gemide beyan edilen pozisyonları görün. Bunlar mürettebat listesinde değiştirilir.
10. **İzin** bölümünü, sonra **İzin türleri**'ni açın. **İzin türü ekle**'ye basın; şirketi, kodu, adı ve bakiye tutulup tutulmayacağını seçin. Türü yetkili başka bir kişi onaylar.
11. **Şirket bakiyesi** tutulan türler için istihdamı açıp **İzin bakiyesi**'ne basın. **Bakiye gir**'i açın, **Açılış bakiyesi**'ni seçin; dakikayı, tarihi ve belge numarasını girin. Girişi yetkili başka bir kişi onaylar.
12. **İzin talepleri** içinde **Yeni izin talebi**'ne basın. Şirketi ve kişiyi, sonra izin türünü, başlangıcı ve bitişi seçin. Bakiye tutuluyorsa **Çalışma dakikası**'nı girin. **Taslağı kaydet**'e basın.
13. Taslağı açıp **Onaya gönder**'e basın. Yetkili başka bir kişi talebi açar ve **Onayla**'ya ya da neden seçerek **Reddet**'e basar.
14. Henüz başlamamış onaylı izni iptal etmek için **İptal iste**'ye basın. İptali yetkili başka bir kişi onaylar veya reddeder.
15. Biri gerçekten gelmediyse **Devamsızlıklar**'ı açıp **Devamsızlık kaydet**'e basın. Gerçek zamanları girin. Varsa onaylı izni bağlayın. Yetkili başka bir kişi **Devamsızlığı doğrula**'ya basar.
16. Bitiş boş bırakıldıysa kişi döndüğünde **Dönüşü kaydet**'e basın. Yetkili başka bir kişi **Dönüşü doğrula**'ya basar.
17. **Kim yok** bölümünde şirketi ve haftayı seçin. Her gün için onaylı izin **Plan**, kaydedilen devamsızlık **Gerçekleşen** olarak görünür.
18. **Sözleşme ve değişiklikler** bölümünü, sonra **Sözleşme türleri**'ni açın. **Sözleşme türü ekle**'ye basın; şirketi, kodu ve adı girin. **Bildirim günü** isteğe bağlıdır ve yalnız hatırlatmanın ne zaman çıkacağını belirler. Türü yetkili başka bir kişi onaylar.
19. **Sözleşmeler** içinde **Yeni sözleşme**'ye basın ve kişiyi seçin. Sözleşme türünü, kodu, ilk ve son günü girin. Belgenin kaynağını ve numarasını yazıp **Taslağı kaydet**'e basın.
20. Taslağı açıp **Onaya gönder**'e basın. Yetkili başka bir kişi önce **Belgeyi doğrula**'ya, sonra **Sözleşmeyi onayla**'ya basar. İsterse **Düzeltme için geri gönder**'e basabilir.
21. Onaylı sözleşmeyi değiştirmek için **Yenileme hazırla** veya **Düzeltme hazırla**'ya basın. İkisi de yeni bir sürüm oluşturur. Sözleşmeyi erken bitirmek için **Sözleşme bitişi iste**'ye basın; kararı yetkili başka bir kişi verir.
22. İstihdamı bitirmek için istihdamı açıp **İstihdam bitişini planla**'ya basın. Bitişi ve nedeni girip **Taslağı kaydet**'e basın. Planı açıp **Onaya gönder**'e basın.
23. **Bu istihdama bağlı kayıtlar** listesini okuyun. Her kaydı açıp kendi sayfasında sonuçlandırın. Ardından yetkili başka bir kişi **Onayla**'ya basar.
24. Bitiş zamanında veya sonrasında **Uygula**'ya basın. İstihdam ancak o zaman biter.
25. Kişiyi başka bir şirkete geçirmek için önce kişi kartında o şirkette taslak bir istihdam ekleyin. Mevcut istihdamı açıp **Yeni şirket geçişi**'ne basın. Taslağı, nedeni ve kontrol listesi numarasını girin.
26. Geçişi onaya gönderin. Yetkili bir kişi **Ayrılınan şirket için onayla**'ya, başka bir kişi **Geçilen şirket için onayla**'ya basar. Geçiş zamanından sonra **Uygula**'ya basın.
27. **Vardiyalar** bölümünü, sonra **Vardiya şablonları**'nı açın. **Vardiya şablonu ekle**'ye basın. Şirketi, kodu, adı, başlangıç ve bitiş saatini ve gereken kişi sayısını girin. Yetkili başka bir kişi **Onayla**'ya basar.
28. **Vardiya planları** içinde **Yeni vardiya planı**'nı açın. Şirketi, gerekiyorsa departmanı, ilk ve son günü seçin. **Taslağı kaydet**'e basın.
29. **Vardiya ekle**'yi açın, şablonu seçin ve her günü işaretleyin. Sonra **Kişi ata**'yı açın, istihdamı seçin ve vardiyaları işaretleyin.
30. Plan gönderilemeyeceğini söylüyorsa belirttiği eksiği giderin. Sonra **Onaya gönder**'e basın.
31. Yetkili başka bir kişi planı açar ve **Yayımla**'ya ya da neden seçerek **Geri gönder**'e basar.
32. Yayımlanmış planı değiştirmek için **Yeni sürüm**'e basın. Kopyayı değiştirip onaya gönderin. Yeni sürüm yayımlanana kadar yayımlanmış sürüm yürürlükte kalır.
33. Vardiya başladıktan sonra yayımlanmış planı açıp **Devam kaydı**'na basın. **Devam kaydı gir**'i açın, gerçek saatleri ve kaynağı girin. Yetkili başka bir kişi **Devam kaydını doğrula**'ya basar.
34. Şirketin kendi kurallarını girmek için **Ayarlar**'ı açın. Şirketi ve **İzin hakkı**'nı seçin; kodu, adı ve ilk günü girin. Sonra izin türünü, izin yılını ve her hizmet kademesi için dakikayı yazın. **Taslağı kaydet**'e basın. Yetkili başka bir kişi **Onayla**'ya basar.
35. Onaylı ayarı değiştirmek için **Yeni sürüm hazırla**'ya basın ve daha sonraki bir ilk gün girin. Önceki sonuçlar hesaplandıkları sürümle kalır. **Kullanımdan kaldır** ayarı bütün sürümleriyle bugün bitirir. Aynı türde yeni bir ayar en erken yarın başlar.
36. İstihdamın **İzin bakiyesi** sayfasını açıp **İzin hakkını hesapla**'ya basın. Son günü girin. Yetkili başka bir kişi hesaplanan dakikayı kontrol eder ve **Onayla**'ya basar.
37. Sözleşmenin dosyasını eklemek için taslağını açın. **Sözleşme belgesi** bölümünde dosyayı seçip **Belge ekle**'ye basın. Belge açma yetkisi olan kişi **Belgeyi aç**'a basar.

38. Çalışma süresi kurallarını girmek için **Ayarlar**'ı açıp **Çalışma süresi**'ni seçin. Şirketin kendi sınırlarını, dinlenme, mola ve fazla mesai değerlerini ve tatil günlerini girin. Şirketin belirtmediği alanı boş bırakın. Yetkili başka bir kişi **Onayla**'ya basar.
39. Tekrarlayan vardiyalar için taslak planda **Haftalık düzen ekle**'yi açın. Şablonu, haftanın günlerini ve dönemi seçin. Şirket tatillerinin atlanıp atlanmayacağını belirtin.
40. Bir kişinin kendi vardiyalarını görmesi için istihdamını açın. **Kendi vardiyaları için hesap** bölümünde **Hesap bağla**'ya basın. Yetkili başka bir kişi **Bağı onayla**'ya basar.
41. Bağlı hesapla **Vardiyalar**'ı, sonra **Vardiyalarım**'ı açın. **Geleceğim** veya **Gelemem**'e basın. Vardiyadan sonra kaydedilen saatleri kontrol edip **Bu saatler doğru** veya **Bu saatler yanlış**'a basın.
42. Vardiya değiştirmek için **Değişim iste**'ye basın, çalışma arkadaşınızın vardiyasını ve bir neden seçin. Arkadaşınız kendi sayfasında **Kabul et**'e basar. Sonra planlayan kişi planda **Değişimi onayla**'ya basar.
43. Biri gelmediyse, geç geldiyse veya erken ayrıldıysa yayımlanmış planı açıp **Gelmeme veya geç kalma bildir**'e basın. Yetkili başka bir kişi **Bildirimi doğrula**'ya basar.
44. Saatleri başka bir sistemden almak için **Devam kaydı**'nı açıp **Dosyadan devam kaydı aktar**'a basın. Dosya numarasını girin ve CSV dosyasını seçin. Her kaydı yetkili başka bir kişi doğrular.
45. Doğrulanmış kaydı düzeltmek için **Doğrulanmış devam kaydını düzelt**'e basın. Yeni kayıt başka bir kişi tarafından doğrulanana kadar eskisi geçerlidir. Doğrulanmış bir gelmeme yanlışsa onu bildirmeyen bir kişi planı açıp **Bildirim doğru değil**'e basar. Ardından devam kaydı doğrulanabilir.
46. Dönem bitince **Kapatmayı iste**'ye basın. Yetkili başka bir kişi **Dönemi kapat**'a ya da neden seçerek **Kapatma**'ya basar. **Yeniden aç** düzeltmeyi yeniden mümkün kılar.
47. **Süreler** bölümü her kişi için planlanan, çalışılan ve fazla mesai sürelerini gösterir. **Süreleri indir (CSV)** listeyi adlar olmadan kaydeder.
48. Departman, görev veya yönetici kaydetmek için istihdamı açın. **Departman, görev ve yönetici** altında **Değişiklik planla**'ya basın. Departmanı ve rolü seçin, görevi yazın, yöneticiyi seçin ve ilk günü girin. **Taslağı kaydet**'e, sonra **Onaya gönder**'e basın.
49. Yetkili başka bir kişi **Onayla**'ya basar. Önceki görev yeri bir gün önce biter. Şirket sayfasındaki **Departmanlara göre kişiler** bugünkü durumu gösterir.
50. Biri ayrılırken veya yer değiştirirken tamamlanacak işleri girmek için **Ayarlar**'da **Ayrılış, geçiş veya değişiklik kontrol listesi**'ni seçin. Kullanıldığı yeri seçip maddeleri yazın. Yetkili başka bir kişi **Onayla**'ya basar.
51. Bitiş planını veya geçişi açıp **Kontrol listesini başlat**'a basın. Her madde için **Tamamlandı olarak kaydet**'e basın, varsa referansı girin. **Uygula** ancak bütün zorunlu maddeler tamamlanınca görünür.
52. Sözleşmeler sayfasındaki **İşlem gerektiren sözleşmeler**, yakında bitecek veya son günü geçmiş sözleşmeleri listeler. Yenileme hazırlayın veya bitişi planlayın.

## Durumlar ne anlama gelir
- **Taslak:** hazırlandı, ama doğrulanmadı veya onaylanmadı.
- **Doğrulandı:** kişi kaydını ikinci bir kişi kontrol etti. Kişi türü değişirse kayıt yeniden Taslak olur.
- **Etkin / Sona erdi / İptal edildi:** onaylı istihdam sürüyor, bitti ya da taslakken geri çekildi.
- **Kullanımdan kalktı:** departman veya numara artık kullanılmıyor. Geçmişi ve kodu kalır.
- **Onay bekliyor:** izin talebi veya bakiye girişi gönderildi, ikinci kişi henüz karar vermedi. Bekleyen talebin dakikaları bakiyeden ayrılmıştır.
- **İptal istendi:** ikinci kişi iptali onaylayana kadar izin geçerlidir.
- **Bakiye tanımlı değil:** onaylı açılış bakiyesi yok. Bu, sıfır da sınırsız da demek değildir.
- **Hesaplanan izin:** dakikalar onaylı şirket kuralından gelir. Kayıtta kural, sürümü ve kapsadığı günler görünür.
- **Kaydedildi, doğrulanmadı / Dönüş doğrulanmadı:** devamsızlığı veya dönüşü bir kişi girdi, ikinci kişi henüz kontrol etmedi.
- **Belge kontrol edilmedi:** belge numarası girildi, ama başka bir kişi henüz doğrulamadı.
- **Tarandı ve saklandı:** dosya virüs taramasından geçti. İçeriğinin kontrol edildiği anlamına gelmez.
- **Yerine yenisi geçti / Erken bitti:** yeni bir sözleşme sürümü veya sözleşmenin bitişi onaylandı. Eski içerik okunabilir kalır.
- **Bitiş istendi:** ikinci kişi bitişi onaylayana kadar sözleşme geçerlidir.
- **Sözleşme süresi geçti:** son gün geride kaldı. İstihdam, kendi planı uygulanana kadar sürer.
- **Bildirim günü yapılandırılmadı:** şirket hatırlatma süresi girmemiş. POSEIDON kendiliğinden bir süre koymaz.
- **Bir taraf onayladı:** şirket geçişi ikinci onayı bekliyor.
- **Uygulandı:** bitiş planı veya geçiş istihdamı değiştirdi.
- **Yayım bekliyor:** vardiya planı gönderildi, henüz yürürlükte değil.
- **Yayımlandı / Yerine yenisi geldi:** vardiya planının bu sürümü yürürlükte ya da yerini daha yeni bir sürüm aldı.
- **Kayıt yok:** bu vardiya için kimse devam kaydı girmedi. Kişinin gelmediği anlamına gelmez.
- **Şirket sınırlarının dışında:** plan, şirketin kendi çalışma süresi kuralındaki bir değeri aşıyor. Gönderilemez ve yayımlanamaz.
- **Kabul edildi, planlayıcı bekleniyor:** iki çalışan da değişimi istiyor, ama plan henüz değişmedi.
- **Bildirildi, doğrulanmadı:** bir kişi gelmeme bildirdi, ikinci kişi henüz kontrol etmedi.
- **Doğrulama bekleyen düzeltme:** geçerli olan hâlâ doğrulanmış kayıttır.
- **Kapatma istendi / Kapalı:** devam kayıtlarının kapatılması istendi ya da kayıtlar kapandı ve değiştirilemez.
- **Bilinmiyor:** bitiş veya mola eksik ya da geçerli bir fazla mesai kuralı yok. Sıfır demek değildir.
- **Daha sonra başlıyor / Geçerli / Geçmiş:** onaylı görev yeri henüz başlamadı, bugün geçerli ya da bitti.
- **Zorunlu maddeler hâlâ açık:** bitiş planı veya geçiş henüz uygulanamaz.
- **Onaylı kontrol listesi yok:** şirket burada bir şey istemiyor. Her şeyin tamamlandığı anlamına gelmez.
- **Tanımlanmamış:** şirketin böyle bir kuralı yok; bu yüzden ona göre denetim yapılmadı.
- **Kayıtlı değil:** bu bilgiyi henüz kimse girmedi. Olumsuz bir yanıt değildir.
- **Ad gizli / Ad kayıtlı değil / Ad okunamıyor:** adı görme yetkiniz yok, ad girilmemiş ya da korumalı depolama adı açamıyor.

## Yapamazsınız / dikkat
- Kendi hazırladığınız kaydı onaylayamaz ve doğrulayamazsınız. Bir kez düzenlediğiniz departman veya izin taslağını, sonradan başkası kaydetse de onaylayamazsınız.
- Yalnız bir kişiye ait hesap onaylayabilir, reddedebilir veya doğrulayabilir.
- Sözleşme, bitiş planı ve geçişte bu kural, yalnız eski bir sürümü değiştirmiş olsanız da geçerlidir.
- Onaylı sözleşme düzenlenmez. Bunun yerine düzeltme hazırlayın.
- İstihdamın bitmesi açık izni, devamsızlığı, atamayı veya sözleşmeyi kapatmaz. Bunlar listelenir ve her birini bir kişi sonuçlandırır. Bitişten sonra süren onaylı atama planı engeller.
- Bitiş planı, yeni sorumlusu olmayan departmanı, yeni yöneticiye ihtiyacı olan kişileri ve hesap bağını listeler. Her birini istihdam sayfasında sonuçlandırın. Erişim yetkisi Kullanıcılar ve yetkiler sayfasında kaldırılır.
- Kontrol listesi, kişilerin onayladığını kaydeder. Erişimi kaldırmaz, ekipmanı geri almaz ve hiçbir kaydı kapatmaz.
- Ayrılan veya yer değiştiren kişi kendi kontrol listesini doldurmaz ve kendi görev yerini onaylamaz.
- Yasal bildirim süresi ve tazminat hesaplanmaz. İzin bakiyesi bitiş planında ve geçişte gösterilir; ama ödenmez, kapatılmaz ve taşınmaz.
- Aynı şirket içindeki yer değişikliği şirket geçişi değildir. **Departman, görev ve yönetici** altında kaydedin. Sözleşmeyi ve gemi görevini değiştirmez.
- Vardiyalarda bu kural yalnız son kişiyi değil, içeriği herhangi bir zamanda değiştiren herkesi kapsar.
- Onaylı departman burada düzenlenmez ve taşınmaz. Bunun için onaylı bir organizasyon değişikliği gerekir; bu özellik henüz yok.
- Departman erişim yetkisi vermez. Yetki, Kullanıcılar ve yetkiler sayfasında verilir.
- Gerekçe ve kaynak alanlarına sağlık, kimlik belgesi veya başka kişisel bilgi yazmayın.
- Kayıtlar silinmez. Hatalı kayıt iptal edilir, sonlandırılır veya kullanımdan kaldırılır ve geçmişte kalır.
- İzin yalnız şirketin kendi onaylı kuralıyla hesaplanır. POSEIDON yasayı bilmez ve kuralı yasaya göre denetlemez.
- Talebin çalışma dakikasını kişiler girer.
- Başlamış izin iptal edilemez. Gönderilmiş talep düzenlenmez: geri çekip yenisini hazırlayın.
- Onaylı izin planı devamsızlığı kanıtlamaz. Devamsızlık kaydı da planı veya bakiyeyi değiştirmez.
- İzin onayı gemi görevini, atamaları veya geminin hazırlık durumunu değiştirmez. Mürettebat planını ayrıca değiştirin.
- Hastalık, tanı veya sağlık belgesi bilgisi yazmayın. Kaynak alanına yalnız boşluksuz, kısa belge numarası girilir.
- Ücret, banka bilgisi ve kimlik numarası bu sayfada tutulmaz. Sözleşmede tarihler, tür, belge numarası ve eklendiyse dosyası bulunur.
- Sözleşme dosyası yalnız taslağa eklenir. İçeriğini yalnız sözleşme belgesi açma yetkisi ayrıca verilmiş kişiler görür.
- Vardiyalar yalnız şirketin kendi onaylı **Çalışma süresi** ayarına göre denetlenir. POSEIDON yasayı bilmez; yayımlanmış plan yasaya uygunluğu kanıtlamaz.
- Fazla mesai yalnız süre olarak gösterilir. Ücret hesaplanmaz ve indirilen dosyada para bilgisi yoktur.
- Kimse kendi değişimine, devamsızlığına veya devam kaydına karar veremez. İstediği, kabul ettiği veya girdiği kayda da karar veremez. Hesap bağı sona erdikten sonra da böyledir. Devam kaydı giren kişi dönemi kapatamaz.
- **Gelemem** gibi bir yanıt planı değiştirmez. Planı planlayan kişi değiştirir veya değişimi onaylar.
- Gelmeme için yalnız genel bir neden seçin. Sağlık ayrıntısı yazmayın.
- Vardiyalar kara personeli içindir. Gemi personelinin saatlerini buraya girmeyin. Onlar çalışma ve dinlenme ekranında tutulur.
- Başlamış vardiya eklenmez, değiştirilmez ve kaldırılmaz. Gerçekte olanı devam kaydı olarak girin.

## Sorun olursa
- **Kişi kaydı doğrulanmamış:** istihdam, kişi doğrulandıktan sonra onaylanabilir.
- **Şirketin sürenin tamamını kapsayan işveren rolü yok:** önce şirkete işveren rolünü ekleyin.
- **Bu departman kodu daha önce kullanılmış:** başka bir kod seçin; kodlar yeniden kullanılmaz.
- **Başlangıç tarihi gelecekte:** departmanı o tarihte veya sonrasında onaylayın.
- **Kişinin bu dönemde zaten izni var:** diğer talebi geri çekin veya iptal edin ya da başka tarih seçin.
- **Bu izin türü için onaylı açılış bakiyesi yok:** önce açılış bakiyesini girin ve onaylatın.
- **Bu izin türü için geçerli onaylı şirket kuralı yok:** **Ayarları aç**'a basıp kuralı girin ya da yetkili kişiden isteyin.
- **İstihdam ilk kuraldan önce başladı:** onaylı bir açılış bakiyesi girin. Hesaplama ertesi gün başlar.
- **Hesaplamadan sonra kayıtlar değişti:** kaydı reddedip yeniden hesaplayın.
- **Bakiye bu talep için yeterli değil:** **İzin bakiyesi**'ne bakın; bekleyen ve onaylı talepler zaten düşülmüştür.
- **Dosya kabul edilmedi:** dosyanın sağlam bir PDF, PNG veya JPEG olduğunu ve boyut sınırını aşmadığını kontrol edin. Sonra yeniden seçin.
- **Şu anda dosya eklenemez ve açılamaz:** sistem yöneticisinden dosya deposunu ve virüs tarayıcısını kurmasını isteyin.
- **Belge başka bir kişi tarafından kontrol edilmedi:** onaylayan kişi önce **Belgeyi doğrula**'ya basar.
- **Kişinin bu dönemde zaten bir ana sözleşmesi var:** diğer sözleşmeyi bitirin veya düzeltin ya da başka gün seçin.
- **Bağlı kayıtlar onaya gönderildikten sonra değişti:** onaylayan kişi planı geri gönderir. Listeyi yeniden kontrol edip tekrar gönderin.
- **Onaylı bir atama bitişten sonra da sürüyor:** önce mürettebat atamaları sayfasında atamayı değiştirin.
- **Bu zaman henüz gelmedi:** planı veya geçişi o zamanda veya sonrasında uygulayın.
- **Bu istihdam açık bir şirket geçişine bağlı:** önce geçişi bitirin veya geri çekin.
- **Bazı yerler boş:** daha çok kişi atayın ya da vardiyayı kaldırıp daha küçük bir sayıyla yeniden ekleyin.
- **Bir kişi o saatte uygun değil:** kişinin onaylı izni, doğrulanmış devamsızlığı veya gemi görevlendirmesi var. Başka birini seçin.
- **Bitiş henüz bilinmiyor:** başka bir kişi doğrulamadan önce devam kaydının bitişini girin.
- **Plan, şirketin girdiği sınırların dışında:** **Şirket sınırlarının dışında** bölümünü okuyun; vardiyayı başkasına verin veya saatleri değiştirin.
- **Hiçbir kayıt aktarılmadı:** belirtilen satırları düzeltip dosyanın tamamını yeniden gönderin.
- **Hesabınız bir kişiye bağlı değil:** personel biriminden bağlamasını isteyin.
- **Kişi bu saatlerin yanlış olduğunu bildirdi:** **Düzelt**'e basıp doğru saatleri girin ve kişinin yeniden kontrol etmesini sağlayın.
- **Bazı vardiyalarda doğrulanmış devam kaydı da doğrulanmış gelmeme de yok:** kapatmadan önce devam kaydını girip doğrulatın veya gelmemeyi bildirin.
- **Bu departmanın o gün zaten bir sorumlusu var:** önce şimdiki sorumlunun değişikliğini planlayın.
- **Seçilen yönetici zaten bu kişiye bağlı:** başka birini seçin.
- **Etkin bir departman gerekir:** departmanı şirket sayfasında ekleyin ve onaylatın.
- **Önce şirket kontrol listesini başlatın / Şirket kontrol listesinin zorunlu maddeleri hâlâ açık:** planı açın, listeyi başlatın ve her zorunlu maddeyi tamamlayın.
- **Kayıt bu arada değişti:** **Yenile**'ye basın ve değişikliği yeniden yapın.
- **Sonuç bilinmiyor:** **Yeniden dene**'ye basın. Aynı istek iki kez kaydedilmez.

## İlgili sayfalar
