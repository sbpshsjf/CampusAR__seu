"""话题证据检查：对研究配置里 12 条「具体问题」各做一次 RAGFlow 检索（只检索、不调用大模型），
把检索到的文档名、相似度、片段前 80 字写进 topic_evidence.md，给审核话题的人看「知识库里到底有没有」。

用法：
    python -I topic_evidence_check.py [--server http://ip:port] [--config research_config.json] [--out 输出目录]

- Key 只从 qa_config.json 读（编辑器：%USERPROFILE%/AppData/LocalLow/SEUAR/SRTP/qa_config.json），
  不打印、不写进任何文件；
- dataset_ids 取助手（chatId）当前挂的知识库；取不到时停止，不猜；
- 检索参数与助手一致：similarity_threshold 0.2、vector_similarity_weight 0.3、top_k 1024、每页 8 条；
- 服务器连不上时只打印原因，退出码 2。
"""
import datetime
import json
import os
import sys
import urllib.error
import urllib.request
from urllib.parse import urlparse

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_CONFIG = os.path.join(HERE, "..", "Assets", "Resources", "Research", "research_config.json")
QA_CONFIG = os.path.join(os.environ.get("USERPROFILE", ""), "AppData", "LocalLow", "SEUAR", "SRTP", "qa_config.json")
PARAMS = {"similarity_threshold": 0.2, "vector_similarity_weight": 0.3, "top_k": 1024, "page": 1, "page_size": 8}


def arg(name, default):
    return sys.argv[sys.argv.index(name) + 1] if name in sys.argv else default


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    if "-h" in sys.argv or "--help" in sys.argv:
        print(__doc__)
        return 0
    qa = json.load(open(QA_CONFIG, encoding="utf-8-sig")) if os.path.exists(QA_CONFIG) else {}
    server = arg("--server", qa.get("qaApiUrl") or qa.get("url") or "")
    u = urlparse(server)
    root = "%s://%s" % (u.scheme, u.netloc)
    key = (qa.get("apiKey") or "").strip()
    chat = (qa.get("chatId") or "").strip()
    config_path = arg("--config", DEFAULT_CONFIG)
    out_dir = arg("--out", os.getcwd())
    print("qa_config.json：", "存在" if os.path.exists(QA_CONFIG) else "不存在（" + QA_CONFIG + "）")
    print("服务器：", root, "；Key：", ("已设置（%d 位）" % len(key)) if key else "未设置")
    if not key:
        print("没有 Key，停止。请在头显或编辑器里的 qa_config.json 填好 Key 后再跑。")
        return 2
    if u.scheme not in ("https", "http") or not u.hostname or not chat:
        print("请在 qa_config.json 填写 RAGFlow 地址（qaApiUrl）与助手 ID（chatId）。")
        return 2
    config = json.load(open(config_path, encoding="utf-8-sig"))

    # 直连，不走系统代理（本机有 TUN 代理时可能 502）
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))

    def call(path, body=None, timeout=15):
        data = None if body is None else json.dumps(body, ensure_ascii=False).encode("utf-8")
        req = urllib.request.Request(root + path, data=data, method="POST" if body is not None else "GET")
        req.add_header("Authorization", "Bearer " + key)
        if body is not None:
            req.add_header("Content-Type", "application/json")
        try:
            with opener.open(req, timeout=timeout) as r:
                return r.status, r.read().decode("utf-8", "replace")
        except urllib.error.HTTPError as e:
            return e.code, e.read().decode("utf-8", "replace")
        except Exception as e:  # 连不上、超时
            return 0, "%s: %s" % (type(e).__name__, e)

    code, body = call("/api/v1/chats?id=%s&page=1&page_size=1" % chat, timeout=8)
    if code == 0:
        print("连不上服务器：", body)
        return 2
    try:
        payload = json.loads(body)
        data = payload.get("data")
        chats = data.get("chats", []) if isinstance(data, dict) else (data or [])
        assistant = chats[0]
    except Exception:
        print("取不到助手配置（HTTP %d）：%s" % (code, body[:200].replace(key, "***")))
        return 2
    dataset_ids = assistant.get("dataset_ids") or assistant.get("kb_ids") or []
    kb_names = assistant.get("kb_names") or []
    if not dataset_ids:
        print("助手没有挂知识库，停止。")
        return 2
    print("助手：", assistant.get("name"), "；知识库：", "、".join(kb_names))

    lines = ["# 话题证据检查", "",
             "> 生成时间 %s；服务器 %s；助手 %s（%s）；配置 v%s（%s）。只检索、不调用大模型；参数 %s。" % (
                 datetime.datetime.now().strftime("%Y-%m-%d %H:%M"), root, assistant.get("name"), "、".join(kb_names),
                 config.get("contentVersion"), config.get("contentStatus"),
                 "，".join("%s=%s" % (k, v) for k, v in PARAMS.items() if k != "page")), ""]
    empty = 0
    for entry in config.get("entries", []):
        q = entry.get("question", "")
        request = dict(PARAMS, question=q, dataset_ids=dataset_ids)
        code, body = call("/api/v1/retrieval", request)
        lines.append("## %s · %s（%s）" % (entry.get("entryId"), entry.get("title"), entry.get("placeId")))
        lines.append("")
        lines.append("问题：" + q)
        lines.append("")
        if code != 200:
            lines.append("检索失败：HTTP %d %s" % (code, body[:200].replace(key, "***")))
            lines.append("")
            print("  %s：检索失败 HTTP %d" % (entry.get("entryId"), code))
            continue
        result = json.loads(body).get("data") or {}
        chunks = result.get("chunks") or []
        if not chunks:
            empty += 1
            lines.append("**没有检索到片段**（阈值 0.2 以下）。审核时请确认这条问题是否有资料支撑。")
        else:
            lines.append("| 文档 | 相似度 | 片段前 80 字 |")
            lines.append("|---|---|---|")
            for c in chunks:
                text = (c.get("content") or c.get("content_with_weight") or "").replace("\r", " ").replace("\n", " ").replace("|", "｜")
                doc = c.get("document_keyword") or c.get("docnm_kwd") or c.get("document_name") or c.get("document_id") or ""
                sim = c.get("similarity")
                lines.append("| %s | %s | %s |" % (doc, ("%.3f" % sim) if isinstance(sim, (int, float)) else sim, text[:80]))
        lines.append("")
        print("  %s：%d 个片段" % (entry.get("entryId"), len(chunks)))
    lines.append("共 %d 条问题，%d 条没有检索到片段。" % (len(config.get("entries", [])), empty))
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, "topic_evidence.md")
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    print("已写入", path)
    return 0


if __name__ == "__main__":
    sys.exit(main())
