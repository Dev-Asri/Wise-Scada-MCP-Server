using System.Collections;
using System.Diagnostics;
using System.Reflection;

namespace WiseScada;

internal sealed partial class Project
{
    internal sealed class FlowModel
    {
        public bool Error, StartAtRuntime, Compiled;
        public string Address, Symbol, Enables, Done, Fault, Result, TagSyncsJson, ParametersJson, CodeJson, Password, Comment;
        public int Interval = 1000, Theme, Blocks;
    }

    internal FlowModel ReadFlow(int id)
    {
        using var r = Open($"Flow_{id}.bin");
        var m = new FlowModel
        {
            Error = r.ReadBoolean(),
            Address = r.ReadString(),
            Symbol = r.ReadString(),
            Enables = r.ReadString(),
            StartAtRuntime = r.ReadBoolean(),
            Interval = r.ReadInt32(),
            Done = r.ReadString(),
            Fault = r.ReadString(),
            Result = r.ReadString(),
            Theme = r.ReadInt32(),
            TagSyncsJson = r.ReadString(),
            ParametersJson = r.ReadString(),
            CodeJson = r.ReadString(),
            Compiled = r.ReadBoolean(),
            Blocks = r.ReadInt32(),
            Password = r.ReadString(),
            Comment = r.ReadString()
        };
        r.End();
        return m;
    }

    internal void WriteFlow(int id, FlowModel m)
    {
        Put($"Flow_{id}.bin", w =>
        {
            w.Write(m.Error);
            w.Write(id.ToString(Inv));
            w.Write(m.Symbol ?? "");
            w.Write(m.Enables ?? "");
            w.Write(m.StartAtRuntime);
            w.Write(m.Interval > 0 ? m.Interval : 1000);
            w.Write(m.Done ?? "");
            w.Write(m.Fault ?? "");
            w.Write(m.Result ?? "");
            w.Write(m.Theme);
            w.Write(string.IsNullOrEmpty(m.TagSyncsJson) ? "[]" : m.TagSyncsJson);
            w.Write(string.IsNullOrEmpty(m.ParametersJson) ? "[]" : m.ParametersJson);
            w.Write(string.IsNullOrEmpty(m.CodeJson) ? "{\"NextId\":1,\"Page\":0,\"Pages\":[{\"Name\":\"Page 1\",\"X\":0,\"Y\":0,\"Zoom\":1}],\"Blocks\":[],\"Lines\":[]}" : m.CodeJson);
            w.Write(m.Compiled);
            w.Write(m.Blocks);
            w.Write(m.Password ?? "");
            w.Write(m.Comment ?? "");
        });
    }

    internal void WriteFlowsIndex(int count)
    {
        byte[] onlineTail = null;
        if (Data.ContainsKey("Flows.bin"))
        {
            using var r = Open("Flows.bin");
            r.ReadInt32();
            int rem = (int)(r.BaseStream.Length - r.BaseStream.Position);
            if (rem > 0) onlineTail = r.ReadBytes(rem);
        }
        Put("Flows.bin", w =>
        {
            w.Write(count);
            if (onlineTail != null && onlineTail.Length > 0)
            {
                w.Write(onlineTail);
            }
            else
            {
                // Default FlowOnline settings: Enable=false, TcpPort=8700, Secure=false, AllIPs=true, IPs="", Address="127.0.0.1"
                w.Write(false);
                w.Write((ushort)8700);
                w.Write(false);
                w.Write(true);
                w.Write("");
                w.Write("127.0.0.1");
            }
        });
    }

    internal static JObject ParseFlowCode(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return JObject.FromObject(new { NextId = 1, Page = 0, Pages = new[] { new { Name = "Page 1", X = 0, Y = 0, Zoom = 1 } }, Blocks = Array.Empty<object>(), Lines = Array.Empty<object>() });
        return Parse(json);
    }

    public List<JObject> Flows()
    {
        var list = new List<JObject>();
        foreach (int id in Ids("Flow"))
        {
            var f = ReadFlow(id);
            var code = ParseFlowCode(f.CodeJson);
            var parameters = string.IsNullOrWhiteSpace(f.ParametersJson) ? new JArray() : JArray.Parse(f.ParametersJson);
            var pages = code["Pages"] as JArray ?? new JArray();
            var blocks = code["Blocks"] as JArray ?? new JArray();
            var lines = code["Lines"] as JArray ?? new JArray();
            list.Add(JObject.FromObject(new
            {
                id,
                address = f.Address,
                name = f.Symbol,
                start_at_runtime = f.StartAtRuntime,
                interval = f.Interval,
                done = f.Done,
                fault = f.Fault,
                result = f.Result,
                theme = f.Theme,
                compiled = f.Compiled,
                error = f.Error,
                blocks = blocks.Count,
                lines = lines.Count,
                pages = pages.Select(p => (string)p["Name"] ?? "").ToList(),
                parameters,
                comment = f.Comment
            }));
        }
        return list;
    }

    public JObject GetFlow(int? flowId, string name)
    {
        int foundId = -1;
        FlowModel found = null;
        if (flowId.HasValue)
        {
            Require(Ids("Flow").Contains(flowId.Value), UiText("Flow not found: ") + flowId.Value);
            foundId = flowId.Value;
            found = ReadFlow(foundId);
        }
        else
        {
            string target = (name ?? "").Trim();
            Require(target.Length > 0, UiText("Specify flow_id or name"));
            foreach (int id in Ids("Flow"))
            {
                var f = ReadFlow(id);
                if (f.Symbol.Equals(target, StringComparison.OrdinalIgnoreCase))
                {
                    foundId = id;
                    found = f;
                    break;
                }
            }
            Require(found != null, UiText("Flow not found: ") + target);
        }
        var code = ParseFlowCode(found.CodeJson);
        var parameters = string.IsNullOrWhiteSpace(found.ParametersJson) ? new JArray() : JArray.Parse(found.ParametersJson);
        return JObject.FromObject(new
        {
            id = foundId,
            address = found.Address,
            name = found.Symbol,
            start_at_runtime = found.StartAtRuntime,
            interval = found.Interval,
            done = found.Done,
            fault = found.Fault,
            result = found.Result,
            theme = found.Theme,
            compiled = found.Compiled,
            error = found.Error,
            parameters,
            pages = code["Pages"] ?? new JArray(),
            blocks = code["Blocks"] ?? new JArray(),
            lines = code["Lines"] ?? new JArray(),
            comment = found.Comment
        });
    }

    static bool IsFlowTagOperand(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim();
        if (s.StartsWith("'", StringComparison.Ordinal) || s.StartsWith("\"", StringComparison.Ordinal)) return false;
        if (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        if (s.StartsWith("temp.", StringComparison.OrdinalIgnoreCase) || s.StartsWith("param.", StringComparison.OrdinalIgnoreCase)) return false;
        if (char.IsDigit(s[0]) || s[0] == '+' || s[0] == '-') return false;
        // Duration or date literal
        if (s.Contains(':') || s.Contains(' ')) return false;
        return Regex.IsMatch(s, @"^[A-Za-z_][A-Za-z0-9_]*$");
    }

    internal static List<(string target, string role)> ExtractFlowRefs(FlowModel f)
    {
        var refs = new List<(string target, string role)>();
        if (IsFlowTagOperand(f.Done)) refs.Add(("tag/" + f.Done.Trim(), "flow_state"));
        if (IsFlowTagOperand(f.Fault)) refs.Add(("tag/" + f.Fault.Trim(), "flow_state"));
        if (IsFlowTagOperand(f.Result)) refs.Add(("tag/" + f.Result.Trim(), "flow_state"));

        var code = ParseFlowCode(f.CodeJson);
        foreach (var blk in code.Rows("Blocks"))
        {
            string bname = (string)blk["Name"] ?? "";
            if (blk["In"] is JArray ins)
                foreach (var v in ins)
                    if (v?.Type == JTokenType.String && IsFlowTagOperand((string)v))
                        refs.Add(("tag/" + ((string)v).Trim(), "flow_in"));
            if (blk["Out"] is JArray outs)
                foreach (var v in outs)
                    if (v?.Type == JTokenType.String && IsFlowTagOperand((string)v))
                        refs.Add(("tag/" + ((string)v).Trim(), "flow_out"));
            if (blk["Set"] is JObject set)
            {
                if (set["Tag"] is JValue tv && tv.Type == JTokenType.String && IsFlowTagOperand((string)tv))
                    refs.Add(("tag/" + ((string)tv).Trim(), "flow_tag"));
                if (bname == "Call Flow" && set["Flow"] is JValue fv && fv.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)fv))
                    refs.Add(("flow/" + ((string)fv).Trim(), "flow_call"));
                if (bname == "Function" && set["Functions"] is JValue fnv && fnv.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)fnv))
                {
                    try
                    {
                        foreach (var fn in JArray.Parse((string)fnv).OfType<JObject>())
                        {
                            string ftype = (string)fn["Type"] ?? "";
                            var prms = fn["Parameters"] as JArray;
                            string p0 = prms != null && prms.Count > 0 ? (string)prms[0] ?? "" : "";
                            if (ftype == "Script" && p0.Length > 0) refs.Add(("script/" + p0, "flow_script"));
                            else if (ftype == "Screen" && p0.Length > 0) refs.Add(("screen/" + p0, "flow_screen"));
                            else if (ftype == "Tag" && IsFlowTagOperand(p0)) refs.Add(("tag/" + p0.Trim(), "flow_tag"));
                        }
                    }
                    catch { }
                }
            }
        }
        return refs.Distinct().ToList();
    }

    internal readonly JArray FlowRepairs = new();

    internal void ApplyFlows(JObject plan, bool runtime)
    {
        if (!plan.Rows("flows").Any()) return;
        var flowList = Ids("Flow").Select(ReadFlow).ToList();
        int oldCount = flowList.Count;
        var catalog = runtime ? FlowHelper.CatalogByName() : new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
        var touchedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in plan.Rows("flows"))
        {
            string fname = ((string)item["name"] ?? "").Trim();
            Require(fname.Length > 0, UiText("Flow name required"));
            bool del = (bool?)item["delete"] ?? false;
            bool upd = (bool?)item["update"] ?? false;
            int idx = flowList.FindIndex(x => x.Symbol.Equals(fname, StringComparison.OrdinalIgnoreCase));
            if (del)
            {
                Require(idx >= 0, UiText("Flow to delete not found: ") + fname);
                flowList.RemoveAt(idx);
                continue;
            }
            FlowModel model;
            if (upd)
            {
                Require(idx >= 0, UiText("Flow to update not found: ") + fname);
                model = flowList[idx];
            }
            else
            {
                Require(idx < 0, UiText("Duplicate flow: ") + fname);
                model = new FlowModel
                {
                    Symbol = fname,
                    Enables = "",
                    StartAtRuntime = true,
                    Interval = 1000,
                    Done = "",
                    Fault = "",
                    Result = "",
                    Theme = 0,
                    TagSyncsJson = "[]",
                    ParametersJson = "[]",
                    Password = "",
                    Comment = ""
                };
                flowList.Add(model);
            }
            touchedNames.Add(fname);

            if (item["parameters"] is JArray rawParams)
            {
                var pArr = new JArray();
                foreach (var p in rawParams.OfType<JObject>())
                {
                    pArr.Add(new JObject
                    {
                        { "Direction", (string)p["direction"] ?? "Input" },
                        { "Name", ((string)p["name"] ?? "").Trim() },
                        { "Type", (string)p["type"] ?? "REAL" },
                        { "Initial", (string)p["initial"] ?? "" }
                    });
                }
                model.ParametersJson = Json(pArr);
                if (item["start_at_runtime"] == null && !upd && pArr.Count > 0)
                    model.StartAtRuntime = false;
            }

            if (item["start_at_runtime"] != null) model.StartAtRuntime = (bool)item["start_at_runtime"];
            if (item["interval"] != null) model.Interval = Math.Max(10, (int)item["interval"]);
            if (item["done"] != null) model.Done = (string)item["done"] ?? "";
            if (item["fault"] != null) model.Fault = (string)item["fault"] ?? "";
            if (item["result"] != null) model.Result = (string)item["result"] ?? "";
            if (item["theme"] != null) model.Theme = (int)item["theme"];
            if (item["comment"] != null) model.Comment = (string)item["comment"] ?? "";

            bool hasGraph = item["blocks"] != null || item["lines"] != null || item["pages"] != null;
            if (hasGraph || !upd)
            {
                var existingCode = upd ? ParseFlowCode(model.CodeJson) : null;
                var pagesArr = new JArray();
                if (item["pages"] is JArray rawPages && rawPages.Count > 0)
                {
                    foreach (var pg in rawPages.OfType<JObject>())
                    {
                        pagesArr.Add(new JObject
                        {
                            { "Name", (string)pg["name"] ?? "Page 1" },
                            { "X", (int?)pg["x"] ?? 0 },
                            { "Y", (int?)pg["y"] ?? 0 },
                            { "Zoom", (double?)pg["zoom"] ?? 1.0 }
                        });
                    }
                }
                else if (existingCode?["Pages"] is JArray ep && ep.Count > 0)
                {
                    pagesArr = (JArray)ep.DeepClone();
                }
                else
                {
                    pagesArr.Add(new JObject { { "Name", "Page 1" }, { "X", 0 }, { "Y", 0 }, { "Zoom", 1 } });
                }

                var rawLines = item["lines"] as JArray ?? (existingCode?["Lines"] as JArray) ?? new JArray();
                var linesArr = new JArray();
                var sources = new Dictionary<(int to, int pin), (int from, int pin)>();
                foreach (var l in rawLines.OfType<JObject>())
                {
                    int fromId = (int)(l["from"] ?? l["From"]);
                    int outIdx = (int)(l["out"] ?? l["Out"] ?? 0);
                    int toId = (int)(l["to"] ?? l["To"]);
                    int inIdx = (int)(l["in"] ?? l["In"] ?? 0);
                    if (sources.TryGetValue((toId, inIdx), out var source))
                    {
                        Require(source == (fromId, outIdx), fname + ": " + UiText("Multiple sources for input {0}.{1}", toId, inIdx));
                        FlowRepairs.Add(JObject.FromObject(new { flow=fname, repair="duplicate_line", from=fromId, output=outIdx, to=toId, input=inIdx }));
                        continue;
                    }
                    sources[(toId, inIdx)] = (fromId, outIdx);
                    linesArr.Add(new JObject { { "From", fromId }, { "Out", outIdx }, { "To", toId }, { "In", inIdx } });
                }

                var rawBlocks = item["blocks"] as JArray ?? (existingCode?["Blocks"] as JArray) ?? new JArray();
                var blocksArr = BuildFlowBlocks(rawBlocks, linesArr, catalog, fname, pagesArr.Count);
                int maxId = blocksArr.OfType<JObject>().Select(b => (int)b["Id"]).DefaultIfEmpty(0).Max();
                var codeObj = new JObject
                {
                    { "NextId", maxId + 1 },
                    { "Page", 0 },
                    { "Pages", pagesArr },
                    { "Blocks", blocksArr },
                    { "Lines", linesArr }
                };
                model.CodeJson = Json(codeObj);
                model.Blocks = blocksArr.Count;
            }
            model.Compiled = false;
            model.Error = false;
        }

        for (int i = 0; i < flowList.Count; i++) WriteFlow(i, flowList[i]);
        for (int i = flowList.Count; i < oldCount; i++) Data.Remove($"Flow_{i}.bin");
        WriteFlowsIndex(flowList.Count);

        if (runtime && flowList.Count > 0)
        {
            var compileReport = FlowHelper.CompileAll(this);
            Require((bool?)compileReport["ok"] == true, (string)compileReport["error"] ?? UiText("Flow compilation failed"));
            var results = compileReport["flows"] as JArray ?? new JArray();
            var errors = new List<string>();
            for (int i = 0; i < flowList.Count; i++)
            {
                var r = results.OfType<JObject>().FirstOrDefault(x => (int?)x["id"] == i);
                Require(r?["has_error"]?.Type == JTokenType.Boolean &&
                    string.Equals((string)r["symbol"], flowList[i].Symbol, StringComparison.OrdinalIgnoreCase),
                    UiText("Missing Flow compiler result: ") + flowList[i].Symbol);
                bool hasErr = (bool)r["has_error"];
                if (hasErr && touchedNames.Contains(flowList[i].Symbol))
                {
                    var msgs = (r["messages"] as JArray ?? new JArray())
                        .OfType<JObject>()
                        .Where(m => (bool?)m["error"] == true)
                        .Select(m => $"Block {m["block"]}: {m["text"]}");
                    errors.Add($"{flowList[i].Symbol}: {string.Join("; ", msgs)}");
                }
                else if (!hasErr)
                {
                    flowList[i].Compiled = true;
                    flowList[i].Error = false;
                    WriteFlow(i, flowList[i]);
                }
            }
            Require(errors.Count == 0, UiText("Flow compilation error: ") + string.Join(" | ", errors));
        }
    }

    JArray BuildFlowBlocks(JArray rawBlocks, JArray linesArr, Dictionary<string, JObject> catalog, string flow, int pageCount)
    {
        var blocks = new List<JObject>();
        var usedIds = new HashSet<int>();
        int autoId = 1;
        // Pre-scan explicit IDs
        foreach (var b in rawBlocks.OfType<JObject>())
            if ((b["id"] ?? b["Id"]) is JToken idTok && idTok.Type == JTokenType.Integer)
                Require(usedIds.Add((int)idTok), flow + ": " + UiText("Duplicate block ID: ") + idTok);

        var needsLayout = new List<(JObject blk, bool hasX, bool hasY)>();
        foreach (var b in rawBlocks.OfType<JObject>())
        {
            int id;
            if ((b["id"] ?? b["Id"]) is JToken idTok && idTok.Type == JTokenType.Integer)
                id = (int)idTok;
            else
            {
                while (usedIds.Contains(autoId)) autoId++;
                id = autoId++;
                usedIds.Add(id);
            }
            string bname = (string)(b["name"] ?? b["Name"]) ?? "";
            Require(bname.Length > 0, UiText("Flow block name required"));
            if (catalog.Count > 0)
                Require(catalog.ContainsKey(bname.Trim()), UiText("Unknown flow block: ") + bname);

            int page = (int?)(b["page"] ?? b["Page"]) ?? 0;
            int count = (int?)(b["count"] ?? b["Count"]) ?? 0;
            var inArr = new JArray();
            var outArr = new JArray();
            var setObj = new JObject();

            Require(page >= 0 && page < pageCount, flow + ": " + UiText("Invalid page for block {0}: {1}", id, page));
            if (catalog.TryGetValue(bname.Trim(), out var spec))
            {
                string canonical = (string)spec["name"];
                if (canonical != bname)
                {
                    FlowRepairs.Add(JObject.FromObject(new { flow, block=id, repair="block_name", before=bname, after=canonical }));
                    bname = canonical;
                }
                string countName = (string)spec["countName"];
                int minC = (int?)spec["min"] ?? 0;
                int defC = (int?)spec["count"] ?? 0;
                if (!string.IsNullOrEmpty(countName))
                {
                    int original = count;
                    if (count <= 0) count = defC;
                    int maxC = (int?)spec["max"] ?? count;
                    count = Math.Max(minC, Math.Min(maxC, count));
                    // Use actual pin shapes: selectors and staged blocks have extra fixed pins.
                    var variants = (JArray)spec["pins"];
                    int inputs = (b["in"] ?? b["In"])?.Count() ?? 0;
                    int outputs = (b["out"] ?? b["Out"])?.Count() ?? 0;
                    foreach (var line in linesArr)
                    {
                        if ((int)line["To"] == id) inputs = Math.Max(inputs, (int)line["In"] + 1);
                        if ((int)line["From"] == id) outputs = Math.Max(outputs, (int)line["Out"] + 1);
                    }
                    bool Fits(int n) => n >= minC && n - minC < variants.Count &&
                        variants[n-minC]["i"].Count() >= inputs && variants[n-minC]["o"].Count() >= outputs;
                    while (count <= maxC && !Fits(count)) count++;
                    Require(count <= maxC, flow + ": " + UiText("Invalid pins for block {0} ({1})", id, bname));
                    if (count != (original > 0 ? original : defC))
                        FlowRepairs.Add(JObject.FromObject(new { flow, block=id, repair="pin_count", before=original, after=count }));
                }
                else count = 0;

                if (spec["set"] is JArray setDefs)
                    foreach (var sd in setDefs.OfType<JObject>())
                        setObj[(string)sd["n"]] = (string)sd["d"] ?? "";

                var pinsList = spec["pins"] as JArray;
                int pinVariant = !string.IsNullOrEmpty(countName) ? Math.Max(0, count - minC) : 0;
                var pinDef = pinsList != null && pinVariant < pinsList.Count ? pinsList[pinVariant] as JObject : null;
                if (pinDef?["i"] is JArray inDefs)
                    foreach (var ip in inDefs.OfType<JObject>())
                        inArr.Add((string)ip["d"] ?? "");
                if (pinDef?["o"] is JArray outDefs)
                    foreach (var _ in outDefs)
                        outArr.Add("");
            }

            if (spec != null)
                Require(((b["in"] ?? b["In"])?.Count() ?? 0) <= inArr.Count &&
                        ((b["out"] ?? b["Out"])?.Count() ?? 0) <= outArr.Count,
                        flow + ": " + UiText("Invalid pins for block {0} ({1})", id, bname));
            if ((b["in"] ?? b["In"]) is JArray userIn)
            {
                for (int k = 0; k < userIn.Count; k++)
                {
                    string val = userIn[k]?.Type == JTokenType.Null ? "" : Convert.ToString(userIn[k], Inv);
                    if (k < inArr.Count) inArr[k] = val;
                    else inArr.Add(val);
                }
            }
            if ((b["out"] ?? b["Out"]) is JArray userOut)
            {
                for (int k = 0; k < userOut.Count; k++)
                {
                    string val = userOut[k]?.Type == JTokenType.Null ? "" : Convert.ToString(userOut[k], Inv);
                    if (k < outArr.Count) outArr[k] = val;
                    else outArr.Add(val);
                }
            }
            if ((b["set"] ?? b["Set"]) is JObject userSet)
                foreach (var prop in userSet.Properties())
                    setObj[prop.Name] = prop.Value?.Type == JTokenType.Null ? "" : Convert.ToString(prop.Value, Inv);

            // Clear input defaults on pins that receive an incoming line (matching Flow.html behavior)
            foreach (var l in linesArr.OfType<JObject>())
            {
                if ((int)l["To"] == id)
                {
                    int inIdx = (int)l["In"];
                    if (inIdx >= 0 && inIdx < inArr.Count && string.IsNullOrEmpty((string)(b["in"] ?? b["In"])?.ElementAtOrDefault(inIdx)))
                        inArr[inIdx] = "";
                }
            }

            var xTok = b["x"] ?? b["X"];
            var yTok = b["y"] ?? b["Y"];
            bool hasX = xTok != null && xTok.Type != JTokenType.Null;
            bool hasY = yTok != null && yTok.Type != JTokenType.Null;
            var obj = new JObject
            {
                { "Id", id },
                { "Name", bname },
                { "X", hasX ? (int)Math.Round((double)xTok) : 0 },
                { "Y", hasY ? (int)Math.Round((double)yTok) : 0 }
            };
            if (page > 0) obj["Page"] = page;
            obj["Count"] = count;
            obj["In"] = inArr;
            obj["Out"] = outArr;
            obj["Set"] = setObj;
            blocks.Add(obj);
            needsLayout.Add((obj, hasX, hasY));
        }

        if (catalog.Count > 0)
        {
            var byId = blocks.ToDictionary(x => (int)x["Id"]);
            foreach (var line in linesArr)
            {
                int from = (int)line["From"], to = (int)line["To"];
                int output = (int)line["Out"], input = (int)line["In"];
                Require(byId.TryGetValue(from, out var src) && byId.TryGetValue(to, out var dst) &&
                    output >= 0 && output < src["Out"].Count() && input >= 0 && input < dst["In"].Count(),
                    flow + ": " + UiText("Invalid connection {0}.{1} -> {2}.{3}", from, output, to, input));
            }
        }

        // Auto-layout any blocks missing X or Y by topological depth per page
        if (needsLayout.Any(n => !n.hasX || !n.hasY))
        {
            var depth = new Dictionary<int, int>();
            foreach (var b in blocks) depth[(int)b["Id"]] = 0;
            for (int iter = 0; iter < blocks.Count; iter++)
            {
                bool changed = false;
                foreach (var l in linesArr.OfType<JObject>())
                {
                    int from = (int)l["From"], to = (int)l["To"];
                    if (depth.TryGetValue(from, out int df) && depth.TryGetValue(to, out int dt) && df + 1 > dt)
                    {
                        depth[to] = df + 1;
                        changed = true;
                    }
                }
                if (!changed) break;
            }
            var rowByPageCol = new Dictionary<(int page, int col), int>();
            foreach (var (blk, hasX, hasY) in needsLayout)
            {
                int id = (int)blk["Id"];
                int pg = (int?)blk["Page"] ?? 0;
                int col = depth[id];
                var key = (pg, col);
                int row = rowByPageCol.TryGetValue(key, out int r) ? r : 0;
                rowByPageCol[key] = row + 1;
                if (!hasX) blk["X"] = 80 + col * 280;
                if (!hasY) blk["Y"] = 60 + row * 140;
            }
        }
        return new JArray(blocks);
    }
}

internal static class FlowHelper
{
    static readonly object CacheLock = new();
    static JArray CachedBlocks;

    internal static JArray LoadCatalog()
    {
        lock (CacheLock)
        {
            if (CachedBlocks != null) return CachedBlocks;
            using var proc = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--wise-flow-helper blocks")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Utf
            });
            var output = proc.StandardOutput.ReadToEndAsync();
            var error = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(20000)) { proc.Kill(); proc.WaitForExit(); throw new TimeoutException(UiText("Flow block catalog timed out")); }
            string json = output.GetAwaiter().GetResult().Trim();
            string err = error.GetAwaiter().GetResult().Trim();
            Require(proc.ExitCode == 0 && json.Length > 0, err.Length > 0 ? err : UiText("Cannot read Wise SCADA Flow block catalog"));
            CachedBlocks = JArray.Parse(json);
            return CachedBlocks;
        }
    }

    internal static Dictionary<string, JObject> CatalogByName()
    {
        var map = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in LoadCatalog().OfType<JObject>())
            map[(string)b["name"]] = b;
        return map;
    }

    internal static JObject QueryBlocks(JObject args)
    {
        string group = ((string)args["group"] ?? "").Trim();
        string query = ((string)args["query"] ?? "").Trim();
        bool details = (bool?)args["include_details"] ?? false;
        var all = LoadCatalog().OfType<JObject>().ToList();
        var groups = all.GroupBy(b => (string)b["group"] ?? "")
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new JObject { { "group", g.Key }, { "count", g.Count() } })
            .ToList();

        var filtered = all.Where(b =>
            (group.Length == 0 || string.Equals((string)b["group"], group, StringComparison.OrdinalIgnoreCase)) &&
            (query.Length == 0 ||
                ((string)b["name"] ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                ((string)b["text"] ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                ((string)b["group"] ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0))
            .ToList();

        bool showDetails = details || (query.Length > 0 && filtered.Count <= 10);
        var items = filtered.Select(b =>
        {
            if (showDetails) return (JObject)b.DeepClone();
            return new JObject
            {
                { "name", b["name"] },
                { "group", b["group"] },
                { "text", b["text"] },
                { "countName", b["countName"] }
            };
        }).ToList();

        return JObject.FromObject(new
        {
            total = all.Count,
            matched = items.Count,
            details = showDetails,
            groups,
            blocks = items
        });
    }

    internal static JObject CompileAll(Project project)
    {
        var path = Path.Combine(Path.GetTempPath(), "WiseFlowCompile-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        try
        {
            foreach (var f in project.Data.Where(f => f.Key.EndsWith(".wscada", StringComparison.OrdinalIgnoreCase) ||
                (Regex.IsMatch(f.Key, @"^[A-Za-z]+(?:_\d+)?\.bin$") && f.Key != "AiChatHistory.bin" && f.Key != "ProjectHistory.bin")))
                File.WriteAllBytes(Path.Combine(path, f.Key), f.Value);
            using var proc = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,
                $"--wise-flow-helper compile {project.Version} \"{path}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Utf,
                WorkingDirectory = path
            });
            var output = proc.StandardOutput.ReadToEndAsync();
            var error = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(30000)) { proc.Kill(); proc.WaitForExit(); throw new TimeoutException(UiText("Flow compilation timed out")); }
            var json = output.GetAwaiter().GetResult().Trim();
            var err = error.GetAwaiter().GetResult().Trim();
            Require(proc.ExitCode == 0 && json.Length > 0, err.Length > 0 ? err : UiText("Cannot run Wise Flow compiler"));
            return JObject.Parse(json);
        }
        catch (Exception ex) { return new JObject { { "ok", false }, { "error", ex.GetBaseException().Message } }; }
        finally { Directory.Delete(path, true); }
    }

    internal static void RunCli(string[] args)
    {
        string action = args[1];
        var asm = WiseValidation.LoadWiseAssembly(out _);
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        using var output = new StreamWriter(Console.OpenStandardOutput(), Utf);

        if (action == "blocks")
        {
            var fb = asm.GetType("WiseSCADA.FlowCore.FlowBlocks", true);
            string json = (string)fb.GetMethod("ToJson", flags).Invoke(null, null);
            output.Write(json);
            return;
        }
        if (action == "compile" && args.Length >= 4)
        {
            var parsed = WiseValidation.ParseVersionArg(args[2]);
            string dir = args[3];
            int wiseVersion = WiseValidation.ResolveWiseVersion(asm, dir, parsed);
            var structures = asm.GetType("WiseSCADA.Structures", true);
            var loader = asm.GetType("WiseSCADA.LoadProjectClass", true);
            FieldInfo Field(string key) => structures.GetField(key, flags);

            // Load dependency sections (Networks, Screens, Pages, Scripts, Flows)
            foreach (string section in new[] { "Networks", "Screens", "Pages", "Scripts", "Flows" })
            {
                string stem = section == "Networks" ? "Network" : section;
                string idxFile = Path.Combine(dir, stem + ".bin");
                var fld = Field(section);
                if (!File.Exists(idxFile) || fld == null) continue;
                using var reader = new BinaryReader(File.OpenRead(idxFile));
                int count = reader.ReadInt32();
                bool display = section is "Screens" or "Pages";
                if (display) count -= 5;
                if (count < 0 || count > 100000) continue;
                var element = fld.FieldType.GetElementType();
                string singular = section.Substring(0, section.Length - 1);
                var single = loader.GetMethod("LoadSingle" + singular, flags);
                if (single == null) continue;
                int first = display ? 1 : 0;
                var array = Array.CreateInstance(element, count + first);
                if (display)
                {
                    Field("User" + singular + "Index")?.SetValue(null, first);
                    array.SetValue(Activator.CreateInstance(element), 0);
                }
                for (int i = first; i < count + first; i++)
                {
                    string record = Path.Combine(dir, singular + "_" + i + ".bin");
                    if (!File.Exists(record)) continue;
                    object[] callArgs = section == "Networks" ? new object[] { record, wiseVersion, true, null } : new object[] { record, wiseVersion };
                    var item = single.Invoke(null, callArgs);
                    if (item != null) array.SetValue(item, i);
                }
                fld.SetValue(null, array);
            }

            var flowsVal = Field("Flows")?.GetValue(null) as Array;
            var results = new JArray();
            if (flowsVal != null)
            {
                for (int i = 0; i < flowsVal.Length; i++)
                {
                    var flowObj = flowsVal.GetValue(i);
                    if (flowObj == null) continue;
                    var t = flowObj.GetType();
                    string sym = (string)(t.GetField("Symbol")?.GetValue(flowObj) ?? "");
                    var prog = t.GetMethod("Compile", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(flowObj, new object[] { false });
                    bool hasErr = (bool)(prog.GetType().GetProperty("HasError").GetValue(prog) ?? false);
                    var msgs = new JArray();
                    if (prog.GetType().GetField("Messages").GetValue(prog) is IEnumerable mList)
                    {
                        foreach (var m in mList)
                        {
                            var mt = m.GetType();
                            msgs.Add(new JObject
                            {
                                { "block", (int)(mt.GetField("Block")?.GetValue(m) ?? mt.GetProperty("Block")?.GetValue(m) ?? 0) },
                                { "text", (string)(mt.GetField("Text")?.GetValue(m) ?? mt.GetProperty("Text")?.GetValue(m) ?? "") },
                                { "error", (bool)(mt.GetField("Error")?.GetValue(m) ?? mt.GetProperty("Error")?.GetValue(m) ?? false) }
                            });
                        }
                    }
                    results.Add(new JObject { { "id", i }, { "symbol", sym }, { "has_error", hasErr }, { "messages", msgs } });
                }
            }
            output.Write(Json(new { ok = true, flows = results }));
            return;
        }
        throw new InvalidDataException("Unknown flow helper action: " + action);
    }
}
