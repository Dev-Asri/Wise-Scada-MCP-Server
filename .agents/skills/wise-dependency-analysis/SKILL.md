---
name: wise-dependency-analysis
description: Trace usage of a Wise SCADA tag, screen, alarm or script. Supports English and Turkish requests.
---

# Dependency analysis

Respond in the user's language (English or Turkish).

Confirm names in audit_project.objects. Pass an object_key such as tag/Level to dependencies. The source uses the target. Report TagRead and TagSet separately. For screen usage, follow screen/Tank to the script key and query again. Track visited keys. Static text analysis can miss dynamic names and include comments. An empty result does not prove absence of use.
