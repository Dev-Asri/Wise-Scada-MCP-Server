# Wise SCADA MCP Server

> Wise SCADA, Fultek firmasına ait bir üründür. Wise SCADA MCP Server (Unofficial) bağımsız bir projedir. Fultek veya Wise SCADA ekibiyle resmî ya da kurumsal bir bağı yoktur. Fultek bu projeyi geliştirmez, onaylamaz veya desteklemez.

[English](README.md) · **Türkçe**

**Yalnızca ticari olmayan kullanım.** [Türkçe lisans](LICENSE.tr.md) · [İngilizce asıl metin](LICENSE)

Wise SCADA projelerini düzenlemek için geliştirilmiş, resmi olmayan bir Windows uygulaması ve Model Context Protocol (MCP) sunucusudur. Ekranları ve etiketleri inceleyebilir, değişiklikleri çalışma kopyasında hazırlayıp kaydetmeden önce karşılaştırabilirsiniz.

**Windows x64** · **WPF / .NET Framework 4.8** · **43 MCP aracı** · **10 beceri kaynağı**

[**Kullanım kılavuzu**](docs/guide.tr.md) · [MCP araç dizini](docs/tools.tr.md) · [Ekran görüntüleri](docs/gallery.tr.md)

[Tanıtım (MP4 · 61 MB)](https://raw.githubusercontent.com/Dev-Asri/Wise-Scada-MCP-Server/main/docs/video/overview.mp4) · [Demo (MP4 · 30 MB)](https://raw.githubusercontent.com/Dev-Asri/Wise-Scada-MCP-Server/main/docs/video/demo.mp4)

[FlowChart örneği](SampleProjects/FlowChart_Sample/flowchart_sample) · [HTML örneği](SampleProjects/HtmlContentPreview) · [Flow videosu](docs/video/WiseScadaFlow.mp4)

Örnek klasörünün tamamını indirin ve içindeki `.wscada` dosyasını Wise SCADA ile açın.

[![Özellikler](docs/images/7.jpg)](docs/gallery.tr.md)


## Kurulum ve bağlantı

Wise SCADA, C# 12 destekli bir .NET SDK ve .NET Framework 4.8 hedefleme paketi gerekir. [Proje dosyası](WiseScadaMCPServer.csproj) yerel DLL dosyalarını `%ProgramW6432%\Fultek\Wise SCADA` altında arar. Başvuru hatası alırsanız bu yolu kontrol edin. NuGet, derleme sırasında Newtonsoft.Json paketini indirir.

Proje kökünde PowerShell ile çalıştırın. Son komut için Codex CLI gerekir.

```powershell
dotnet build WiseScadaMCPServer.csproj -c Release
$exe = (Resolve-Path .\bin\Release\net48\WiseScadaMCPServer.exe).Path
codex mcp add wise-scada -- "$exe" --stdio
```

Masaüstü paneli için [Start.bat](Start.bat) dosyasına çift tıklayın. Dosya uygulamayı derleyip otomatik modda açar. Diğer MCP istemcilerinde EXE yolunu ve `--stdio` argümanını kullanın. Derleme çıktısını aynı klasörde tutun. Python yalnızca test istemcisi için gereklidir.

## İlk deneme

> Açık projeleri listele. Seçili projenin ekranlarını ve yerel etiketlerini göster. Dosyaları değiştirmeden eksik etiket bağlantılarını raporla.

## Genel Wise SCADA Proje Desteği

1.0.x.x projelerinde değişiklik yapmadan önce `check_compatibility` çalıştırın.
- **Otomatik algılama:** Bilgisayarda açık olan Wise SCADA pencerelerindeki `.wscada` projelerini otomatik listeler.
- **Diskten seçme (`📂`):** Paneldeki proje seçicinin yanındaki klasör butonuyla Wise SCADA açık olmasa bile diskteki herhangi bir `.wscada` projesine bağlanabilirsiniz.
- **MCP üzerinden seçme (`select_project`):** AI istemcisi `select_project(path)` aracıyla belirtilen herhangi bir proje klasörüne veya `.wscada` dosyasına geçiş yapabilir. İsteğe bağlı olarak `WISE_PROJECT` ortam değişkeniyle tek proje sabitlenebilir.
- `TestFixture` klasörü yalnızca geliştirme sırasında `verify.bat` otomatik testleri için kullanılır.

- **Kaydedilmedi** çalışma kopyasında (`<Proje_Adi>_Preview`) bekleyen değişiklik olduğunu gösterir. Her seçili proje için sabit `<Proje_Adi>_Preview` klasörü kullanılır (ör. `Sample Project` → `Sample_Project_Preview\Sample_Project_Preview.wscada`); rastgele/hash isimli klasörler oluşturulmaz. Panel kapatıldığında çalışma kaybolmaz.
- **Önizle** veya **Hızlı İşlemler → Wise SCADA’da Önizle** sabit `<Proje_Adi>_Preview\<Proje_Adi>_Preview.wscada` dosyasını Wise SCADA Editör'de açar. Editörde yaptığınız derleme/düzenlemeler korunur; asıl proje klasörü değişmez.
- **Kaydet** `<Proje_Adi>_Preview` içindeki değişen `.bin` ve `Images/` dosyalarını asıl proje klasörüne kopyalar; orijinal `.wscada` adı korunur. Asıl proje dışarıdan değiştiyse kayıt durur.
- **Hızlı İşlemler → Taslağı İptal Et** asıl projeyi değiştirmeden bekleyen `_Preview` taslağını kaldırır.
- Tema, dil, üstte tutma, onay modu, günlük tercihi, sekmeler, pencere boyutu ve ekran seçimi .dashboard/preferences.json içinde saklanır. Otomatik onay seçimi de sonraki açılışta geçerlidir.
- Manuel onay panel açıkken MCP yazma isteklerini 90 saniye bekletir. Otomatik modda veya panel kapalıyken ek onay sorulmaz. Taslağı hazırlamak kaydetme anlamına gelmez. .dashboard dizinini özel tutun.

## MCP akışı

1. `list_projects` ve `project_info` ile konumu doğrulayın. `get_project`, `list_networks`, `list_tags`, `list_screens`, `get_screen`, `list_alarms`, `list_recipes`, `list_triggers`, `list_users` ve `get_script` bekleyen değişiklikleri de gösterir. `search_docs` ile resmi Wise SCADA yardım dokümantasyonunda (`.help/tr` veya `.help/en` altında kendi `.htm` dosyalarınızla) çevrimdışı arama yapılabilir.
2. `build_project` için örnek plan [example.json](Examples/example.json) içindedir; haberleşme ağları (`networks`: Profinet, Modbus TCP/UDP/RTU, OPC UA Client vb.), etiketler (`tags`: `BOOL`..`LREAL`, `STRING`, `historicals`, Internal gelişmiş adresleme `.BIT`/`.SCALE`), hibrit ekran bileşenleri (`screens`), alarmlar (`alarms`), reçeteler (`recipes`), tetikleyiciler (`triggers`), C# scriptler (`scripts`) ve kullanıcı/yetkiler (`users`) üzerinde ekleme, güncelleme (`update: true`) ve silme (`delete: true`) desteklenir. `preview=true` doğrulama yapar; `preview=false` değişikliği taslağa ekler. Yeni ekran için `name`, mevcut ekran için `id` verin.
3. `compare_projects` disk ile taslağı karşılaştırır. `audit_project`, `dependencies`, `check_compatibility` ve `check_scripts` statik kontrol yapar. C# kontrolünde Wise SCADA tip takma adları (`BOOL`, `INT`, `REAL`, `STRING` vb.) ile `TagRead`, `TagSet`, `SCADAFunctionRun` ve `TagTimeStampRead/Write/Changed` taklitleri kullanılır. Editör ve Runtime doğrulaması ayrıca gerekir.
4. Kullanıcı kaydetmek istediğinde `draft_status` ile güncel `draft_id` alın ve `save_project` çağırın. Kullanıcı vazgeçerse `discard_draft` kullanın. `backup_project` ayrı açık istek üzerine diskteki kayıtları arşivler.
5. `list_skills` 10 MCP kaynağını listeler.
6. TIA Portal Openness salt okunur entegrasyonu ayrı `WiseScada.TiaReader.exe` yardımcı süreciyle çalışır (`list_tia_sessions`, `read_tia_project`, `list_tia_tags`, `get_tia_db`). Açık TIA Portal oturumundan PLC etiketlerini ve DB alanlarını okur, `.dashboard/tia-cache.json` içinde önbelleğe alır; PLC projesinde veya canlı PLC'de değişiklik yapmaz. Paneldeki **TIA Portal** sekmesinden oturum tarama, PLC okuma ve AI talimatı kopyalama yapılabilir.

## Wise Symbol
Yerel nesne için list_symbol_categories, list_symbols veya search_symbols ile İngilizce ad ara (pump, valve, blower). preview_symbol ile katalog görselini kontrol et. add_symbol veya build_project içinde kind=Symbol ve tam symbol_id kullan. MCP sembollerinde set_symbol_style ile symbol_color ve symbol_on_color (#RRGGBB), bind_symbol_tag ile BOOL symbol_tag ayarla. Boş symbol_tag bağı kaldırır. Düzenleme araçlarında preview varsayılan olarak true, false taslak oluşturur. Sembol durumunu göstermek için ek script veya zamanlayıcı gerekmez. Kayıt öncesi audit_project ve check_scripts çalıştır.

## Değişiklikleri doğrulama

Wise SCADA, Python 3.12 veya üzeri ve uv kurulu bir Windows ortamında çalıştırın.

```powershell
uv sync --locked
.\verify.bat
```

Release derlemesinde uyarılar hata sayılır. Testler editör bileşenlerini, geçici projede taslak kaydetmeyi ve MCP araçlarını denetler. Yardım araması için iki geçici örnek konu oluşturulur. EXE kilitliyse `.\verify.bat --alternate` kullanın. Sayfaları editörde açma ve Runtime denemeleri ayrıca yapılmalıdır.

## Lisans

Özgün ve değiştirilmiş sürümler yalnızca ücretsiz ve aynı lisansla dağıtılabilir. Satış, ücretli hizmetlere dahil etme ve ticari faaliyetlerde şirket içi kullanım yasaktır. Özel değişiklikleri yayımlamak zorunlu değildir. TIAgent kaynaklı bölümlerin [ayrı lisansı](LICENSE-TIAgent.txt) korunur. Wise SCADA ve TIA Portal ayrı kurulur.

## Köprüsün ile başlama

Wise SCADA MCP bağlantılı yapay zekâ sohbetine aşağıdaki örneği yapıştırın. İngilizce karşılığı **Bridge** ifadesidir. F1 ile yardımı açıp iki dilde de rolü arayabilirsiniz.

> Köprüsün. Aktif Wise SCADA projesini doğrula. Ekran adlarını, kimliklerini ve nesne sayılarını listele. Hiçbir şeyi değiştirme veya kaydetme.

## Masaüstü paneli

İlk açılışta varsayılan dil İngilizcedir. **Appearance → Language** menüsünden Türkçeyi seçebilirsiniz. Panel kayıtlı dil tercihinizi korur. Uygulamayı [Start.bat](Start.bat) ile başlatın. Yeni çalışma kopyaları `_Preview` uzantılı klasörde oluşturulur. Mevcut `_yedek` taslakları yerinde açılır.

Başlıktaki çapraz ok ile kompakt görünüme geçin. Boş alana çift tıklayarak önceki boyuta dönün. Ana ve kompakt görünüm ayrı tema tercihleri kullanır. Manuel onay talebi geldiğinde kompakt panel genişler.

**F1 → MCP araçları → get_screen → Talimat Hazırla’ya aktar** yolunu izleyin. JSON içindeki screen_id değerini list_screens sonucuyla değiştirin. Talimat oluştur ile güncel metni hazırlayıp kontrol edin ve kopyalayın. Form araç çağrısını çalıştırmaz. JSON denetimi, örnekteki nesnelerin projenizde bulunduğunu doğrulamaz.

Yardımda 43 araç, 18 tasarım senaryosu, 12 Flow örneği, 10 beceri kaynağı ve 15 genel talimat şablonu forma aktarılabilir. Tasarım bölümünde C#, alarm, reçete, tetikleyici ve haberleşme örneklerini bulabilirsiniz. **Yardım → Flows** bölümünde PID, pompa, motor, zamanlayıcı ve çok sayfalı diyagram örneklerini sanal girişlerle inceleyebilirsiniz. JSON içeriğini düzenlemek için örneği talimat formuna aktarın. [Örnek kataloğu](Resources/McpExamples.json) her iki dilde ortaktır. Teknik Bilgiler Sayfası üzerinden MCP komutuna, AI rolüne ve ajan protokolüne ulaşabilirsiniz.

Yeni ana pencere, kompakt görünüm, talimat ve yardım tasarımlarının TIAgent kaynaklı bölümleri [TIAgent Noncommercial License 1.0](LICENSE-TIAgent-UI.txt) kapsamındadır. Önceki MIT bildirimini eski bileşenler için koruyoruz.
