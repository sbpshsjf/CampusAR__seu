"""详情资料卡生成工具的自测（B 组详情资料卡，2026-10-28）：解析定稿文稿、核对类目和提示、不照抄讲解稿、坏输入报错。
用法：python -I test_detail_cards.py    （通过时退出码 0）
"""
import importlib.util
import os
import re
import sys
import unittest

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
COPY = os.path.join(ROOT, "docs", "详情资料", "四站详情文稿.md")
NARRATION = os.path.join(ROOT, "Assets", "Editor", "Tour", "TourNarrationScripts.cs")

spec = importlib.util.spec_from_file_location("build_detail_cards", os.path.join(HERE, "build_detail_cards.py"))
tool = importlib.util.module_from_spec(spec)
spec.loader.exec_module(tool)

CATEGORY_IDS = ["history", "architecture", "people", "today"]
PUNCT = re.compile(r"[\W_]")
# 知识库没有前工院现状的条目，这一类允许用讲解稿的内容（设计 §4.2）
NARRATION_ALLOWED = {("seu_qian_01", "today")}


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def sentences(text):
    return [s.strip() for s in re.split(r"[。；\n]", text) if PUNCT.sub("", s)]


def narration_scripts():
    """locationId → 讲解稿（拼起 C# 里相邻的字符串字面量）。"""
    src = read(NARRATION)
    result = {}
    for m in re.finditer(r'\{\s*"(seu_\w+)",\s*((?:"(?:[^"\\]|\\.)*"\s*\+?\s*)+)\}', src):
        parts = re.findall(r'"((?:[^"\\]|\\.)*)"', m.group(2))
        result[m.group(1)] = "".join(parts).replace("\\n", "\n")
    return result


def minimal(cards_by_place=None):
    """造一份最小文稿：cards_by_place = {地名: [(类目名, 提示, 正文), ...]}。"""
    if cards_by_place is None:
        cards_by_place = {name: [(t, "提示", "正文。") for t in tool.CATEGORY_TITLES] for name in tool.PLACES}
    out = ["# 标题", "", "- 说明", ""]
    for name, cards in cards_by_place.items():
        out += ["## " + name, ""]
        for title, hint, text in cards:
            out += ["### %s　｜提示：%s" % (title, hint), "", text, "", "> 出处：x", ""]
    return "\n".join(out)


class DetailCardsTest(unittest.TestCase):
    def setUp(self):
        self.data = tool.parse(read(COPY))

    def test_parse_final_copy(self):
        self.assertEqual([c["id"] for c in self.data["categories"]], CATEGORY_IDS)
        self.assertEqual([c["title"] for c in self.data["categories"]], ["历史沿革", "建筑特色", "人物与故事", "今天的它"])
        self.assertEqual([c["icon"] for c in self.data["categories"]], ["history", "account_balance", "people", "place"])
        self.assertEqual([p["locationId"] for p in self.data["places"]], ["seu_door_01", "seu_dlt_01", "seu_mei_01", "seu_qian_01"])
        for place in self.data["places"]:
            self.assertEqual([c["category"] for c in place["cards"]], CATEGORY_IDS, place["locationId"])
            for card in place["cards"]:
                self.assertTrue(card["text"].strip(), (place["locationId"], card["category"]))
                self.assertNotIn("出处", card["text"])
                self.assertNotIn(">", card["text"])
        door = self.data["places"][0]["cards"]
        self.assertEqual(door[2]["hint"], "校名题字的来历")
        self.assertTrue(door[0]["text"].startswith("这座大门建于1933年"))
        self.assertEqual(self.data["version"], "2026-10-28.1")

    def test_hint_length(self):
        for place in self.data["places"]:
            for card in place["cards"]:
                self.assertLessEqual(len(PUNCT.sub("", card["hint"])), 10, (place["locationId"], card["hint"]))

    def test_not_copy_of_narration(self):
        scripts = narration_scripts()
        self.assertEqual(sorted(scripts), ["seu_dlt_01", "seu_door_01", "seu_mei_01", "seu_qian_01"])
        for place in self.data["places"]:
            told = set(sentences(scripts[place["locationId"]]))
            for card in place["cards"]:
                if (place["locationId"], card["category"]) in NARRATION_ALLOWED:
                    continue
                same = [s for s in sentences(card["text"]) if s in told]
                self.assertEqual(same, [], (place["locationId"], card["category"]))

    def test_bad_input(self):
        good = {name: [(t, "提示", "正文。") for t in tool.CATEGORY_TITLES] for name in tool.PLACES}
        tool.parse(minimal(good))  # 最小文稿本身合法

        missing = dict(good); missing["梅庵"] = good["梅庵"][:3]
        with self.assertRaisesRegex(ValueError, "梅庵"):
            tool.parse(minimal(missing))

        duplicate = dict(good); duplicate["大礼堂"] = good["大礼堂"][:3] + [good["大礼堂"][0]]
        with self.assertRaisesRegex(ValueError, "大礼堂.*历史沿革"):
            tool.parse(minimal(duplicate))

        unknown = dict(good); unknown["中大院"] = good["梅庵"]
        with self.assertRaisesRegex(ValueError, "中大院"):
            tool.parse(minimal(unknown))


if __name__ == "__main__":
    unittest.main(verbosity=1)
