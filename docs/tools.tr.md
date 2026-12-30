# MCP araç dizini

> Wise SCADA, Fultek firmasına ait bir üründür. Wise SCADA MCP Server (Unofficial) bağımsız bir projedir. Fultek veya Wise SCADA ekibiyle resmî ya da kurumsal bir bağı yoktur. Fultek bu projeyi geliştirmez, onaylamaz veya desteklemez.

[README](../README.tr.md) · [Kullanım kılavuzu](guide.tr.md) · [JSON Schema](../Resources/Tools.json)

Çizgi, şemada zorunlu parametre bulunmadığını gösterir. İşleme göre ek değer gerekebilir. Yazmadan önce güncel taslağı ve projeyi doğrulayın.

| Araç | İşlev | Zorunlu | İsteğe bağlı |
|---|---|---|---|
| `project_info` | Proje bilgilerini oku | — | — |
| `list_tags` | Etiketleri filtrele | — | query |
| `get_screen` | Nesneleri ve koordinatları incele | screen_id | — |
| `list_screens` | Ekran kimliklerini bul | — | — |
| `build_project` | Planı önizle veya taslağa uygula | plan | preview |
| `draft_status` | Güncel taslak kimliğini al | — | — |
| `save_project` | Onaylanan değişiklikleri kaydet | draft_id | — |
| `discard_draft` | Bekleyen değişiklikleri sil | draft_id | — |
| `list_projects` | Projeleri bul | — | — |
| `get_project` | Proje ayrıntılarını oku | — | project_id |
| `suggest_project_fixes` | Onarım önerilerini incele | — | inspect_draft, project_id |
| `apply_project_fixes` | Seçili düzeltmeleri proje parmak iziyle uygula | fingerprint, fixes | project_id, preview |
| `audit_tag_bindings` | Nesne bağlantılarını incele | — | project_id |
| `audit_project` | Proje bulgularını incele | — | project_id |
| `dependencies` | Değişiklik öncesi başvuruları izle | — | project_id, object_key |
| `compare_projects` | Proje nesnelerini karşılaştır | — | — |
| `check_compatibility` | Sürüm uyumunu denetle | — | project_id |
| `backup_project` | Ayrı yedek oluştur | — | project_id |
| `check_scripts` | Runtime açmadan betikleri denetle | project_id | — |
| `list_skills` | İş akışı rehberlerini listele | — | — |
| `list_tia_sessions` | Açık TIA oturumlarını bul | — | — |
| `read_tia_project` | PLC proje verilerini oku | — | pid, plc, refresh |
| `list_tia_tags` | PLC etiketlerini filtrele | — | pid, plc, query, table, accessible_only, limit, refresh |
| `get_tia_db` | Veri bloğu alanlarını incele | — | name, number, pid, plc, query, accessible_only, limit, refresh |
| `add_image` | Resim ekle | name | source_path, base64 |
| `list_networks` | Ağları incele | — | — |
| `list_alarms` | Alarm tanımlarını incele | — | — |
| `list_recipes` | Reçeteleri listele | — | — |
| `get_script` | Betik kaynağını incele | — | name |
| `search_docs` | Yerel yardımda ara | — | query, topic, limit |
| `list_triggers` | Tetikleyicileri incele | — | — |
| `list_users` | Proje kullanıcılarını listele | — | — |
| `select_project` | Proje yolunu seç | path | — |
| `list_symbol_categories` | Sembol gruplarına göz at | — | — |
| `list_symbols` | Sembolleri listele | — | category, limit, offset |
| `search_symbols` | Anahtar sözcükle sembol ara | query | category, limit, offset |
| `preview_symbol` | Yerleştirmeden önce sembolü incele | symbol_id | — |
| `add_symbol` | Sayfaya sembol yerleştir | screen_id, name, symbol_id | preview, x, y, width, height, symbol_color, symbol_tag, symbol_on_color |
| `set_symbol_style` | Sembol görünümünü düzenle | screen_id, name | preview, x, y, width, height, symbol_color, symbol_on_color |
| `bind_symbol_tag` | Sembolü etikete bağla | screen_id, name, symbol_tag | preview, symbol_on_color |
