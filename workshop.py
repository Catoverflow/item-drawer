#!/usr/bin/env python3
"""Publishes the mod to the Steam Workshop through Steam's own API.

Unlike steamcmd's workshop_build_item, this can set the item's tags. It needs the Steam client
running and logged in with an account that owns the game, and a 64-bit libsteam_api.so, which
most Linux games on Steam ship (one is picked from the Steam library; STEAM_API_LIB overrides).

    ./workshop.py --check                  talk to Steam, upload nothing
    ./workshop.py "what changed"           build and upload; a new item starts hidden
    ./workshop.py --unlisted "what changed"  same, and make the item reachable by its link only
    ./workshop.py --public "what changed"  same, and make the item public
    ./workshop.py --tags-only              only set the tags of the existing item
    ./workshop.py --content-only "note"    only the mod's files; preview, tags and text stay as on Steam
    ./workshop.py --text-only              only the title and description below, in both languages
    ./workshop.py --content-only --text-only "note"   the mod's files and the text, in one go
    ./workshop.py --text --gallery "what changed"     everything: files, thumbnail, tags, text, gallery pictures
    ./workshop.py --gallery                only send the gallery pictures again
    ./workshop.py --new-pictures           only add the gallery pictures Steam does not have yet
    ./workshop.py --picture NAME           only send that one gallery picture (its address changes: send the text after it)
    ./workshop.py --preview-only           only send preview.png, the item's thumbnail

The first upload creates the item and stores its id in workshop_id; later runs update it.
Title and description, English and Simplified Chinese, are sent when the item is created, and
afterwards only with --text or --text-only, so edits made on the item's Steam page are kept.

Pictures, all optional and all under 1 MB: preview.png is the item's thumbnail on the Workshop
(and in the game's mod list); gallery/*.gif and *.png are the pictures in the gallery on the item's page,
in name order. They are sent when the item is created, and afterwards only with --gallery, which
replaces a picture Steam has under the same file name where it stands and adds any other.

The description shows the gallery pictures in the text as well: a line "[gallery:NAME]" stands
for gallery/NAME.gif (or .png) and is replaced by the address Steam gave that picture (asked from Steam
after the upload). A picture Steam does not have yet leaves its line out.
"""

import argparse
import ctypes
import glob
import os
import re
import subprocess
import sys
import time

APP_ID = 4348910
TITLE = "Item Drawer"
# English and Simplified Chinese descriptions for the item's Steam Workshop page.
DESCRIPTION = (
    "[h2]This mod is so broken[/h2]\n"
    "Yes! It kills space management, but also brings you the pleasure of automation. Feel free to update the stack limit (8~inf) in settings to balance out. It's the necessary cost of optimization, as the number of individual items in storage is also reduced by N times by drawers.\n"
    "\n"
    "It is still in beta, feedback is welcome! Please unload all drawers before unsubscribing.\n"
    "[h1]Introduction[/h1]\n"
    "Inspired by Minecraft's Storage Drawers mod, drawers can hold some amount of one item (configurable in settings) to drastically [b]reduce late-game lag[/b], with [b]full support for hoppers[/b] and decent support for other modding items.\n"
    "[gallery:1-stack]\n"
    "[h2]Create/merge a drawer[/h2]\n"
    "Drag an item onto an [b]identical[/b] one to create an Item Drawer, and drag drawers together to merge them. Hold Alt and drag a drawer to take out a single item, hold Shift and drag to split it in half, or right-click and choose Unload to take everything out and destroy the drawer (unless it is connected to a hopper).\n"
    "Only strictly identical items can go into the same drawer, including quality, durability, tags, etc. Living creatures, liquid containers (wine aside) and items with inventory slots cannot be placed in drawers, and pinned items won't be merged automatically.\n"
    "\n"
    "[b]Auto-creating drawers can be turned off for a specific item[/b] by right-clicking its drawer and choosing Toggle.\n"
    "[h2]Work withthe hoppers[/h2]\n"
    "[gallery:2-hoppers]\n"
    "Drag a drawer onto a hopper intake/outlet (or a hopper onto a drawer) to connect it, and drag it again to disconnect. This is also the recommended way to connect a machine's output to a drawer as shown in the gif. As long as a drawer is connected to any hopper, it won't be automatically destroyed when empty.\n"
    "\n"
    "If a drawer (with [i]auto-merge[/i] enabled) and a hopper co-exists in the same place, the order in which new items will be processed is: existing drawers - hopper - new drawers if new items can be merged and [i]auto-create[/i] is on)\n"
    "[h2]To fill a machine[/h2]\n"
    "[gallery:3-feed]\n"
    "Dragging a drawer onto a machine or container will automatically deposit items until it is full. Compatible with other mods.\n"
    "[h2]Equip the items[/h2]\n"
    "[gallery:6-equip]\n"
    "A drawer can be equipped and applied to use the items inside (include but not limited to ingots, parts, pills and similar mod items).\n"
    "[h2]Selling[/h2]\n"
    "[gallery:4-sell]\n"
    "A drawer can be sold as a single item for the combined value of its contents. When placed in a display case, its value is calculated based on all items inside. Variety customer can buy the drawers if allowed in the mod settings.\n"
    "[h2]Appearance[/h2]\n"
    "[gallery:5-looks]\n"
    "You can configure drawers' looking in settings by\n"
    "- [b]Frame[/b] ([b]Corners[/b] / 3D frame / Flat frame / None)\n"
    "- [b]Background[/b] ([b]Light[/b] / Dark / Inverted / None)\n"
    "- [b]Item[/b] ([b]Ghost[/b] / Normal)\n"
    "[h2]Setting[/h2]\n"
    "Auto-creating drawers, auto-merging into existing drawers, Alt/Shift drag-splitting, whether Variety customers buy whole drawers, stack limit (8 to 1024, or no limit), and drawer appearance can all be configured in the settings.\n"
    "[h2]Mod combo[/h2]\n"
    "[gallery:7-compat]\n"
    "112 wine bottles, none clicked by hand:\n"
    "- Printed with [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829069448]水瓶打印机增强[/url] (better bottle printer).\n"
    "- Filled by box-select with the equipped tank of [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3843373378]Wild's Network Expanded[/url] ([url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829957165]Pen's QoL[/url]).\n"
    "- Berries shared out of two drawers by [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3848227969]Batch Wine[/url].\n"
    "- Arranged with [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829206666]Smart Inventory Arrange[/url]: one drawer of 112.\n"
    "Berry pictures: [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3841981172]更好的荧光梅显示[/url]. Wine score and time in the tooltip: [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3828868413]Item Details[/url].\n"
    "[h2]Compatibility[/h2]\n"
    "Works with a wide range of mods. For example, mods that appear in the GIFs: [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3845689275]Immersive Item & UI[/url], [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3836668350]素素的超科技催陈器[/url] (the hypertech wine ager), [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829957165]Pen's QoL[/url], and [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3844812991]Artisan Workshop[/url], [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3841981172]更好的荧光梅显示[/url] (better berry display).\n"
    "\n"
    "Let me know if any mod is incompatible. I will need some log files to debug:\n"
    "Windows:\n"
    "%USERPROFILE%\\AppData\\LocalLow\\Questing Goose Studio\\Probably Stolen\\\n"
    "Linux/Steam Deck: ~/.local/share/Steam/steamapps/compatdata/4348910/pfx/drive_c/users/steamuser/AppData/LocalLow/Questing Goose Studio/Probably Stolen/\n"
    "I need GameLog_<date>_<time>.txt, Player.log and mod-audit.log. You can upload them to https://pastebin.com/ and post the link here, open an issue on Github, or reply and upload the logs in [url=https://discord.com/channels/1315752321975845004/1577509805067739136]Probably Stolen's Discord channel[/url]\n"
    "[h2]Known issues[/h2]\n"
    "- Please unload drawers for overnight blackmarket exchange, there are some problems not fixed yet. But drawers are compatible with [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3843448218]Instant Promo Refresh[/url]\n"
    "- It's more common for drag-splitting gesture to conflict with other mods. For compatibility, you can disable it in settings if other mods have the same gestures. Alt/Shift on the items inside drawers are still allowed.\n"
    "- On mod machines, you may need to drag item out from drawers (with shift) to use its items, or connect them using hoppers. This is expected due to the compatibility requirements for a variety of different implementations. If they don't support hoppers, ask their authors to support it :3\n"
    "[h2]Next Step[/h2]\n"
    "Current development is focused on [b]performance, stability and mod compatibility[/b]. I want to avoid patches just for some specific mods, fixes need to support all mods using the same implementation (or hack).\n"
    "[h2]Changelog[/h2]\n"
    "[b]0.8[/b]\n"
    "- Crime evidence, fines and seizures now multiply the item count in a drawer.\n"
    "- Variety customers buy the entire drawer. I like this features, so I kept it: you can enable this in settings.\n"
    "- Auto-creating drawers can be turned off for a specific item.\n"
    "- Drawers can be clicked anywhere within their cells.\n"
    "- Fixed errors on the game's default branch.\n"
    "- Added Appearance and Stack limit settings.\n"
    "- Localized settings across all 11 languages.\n"
    "- Removed unused setting.\n"
    "- Fixed sprites for items from other mods, feeding open machine windows by dropping on items inside, and hand-made drawers getting auto-merged.\n"
    "[b]0.7[/b]\n"
    "- Auto-adding now merges arriving drawers into matching drawers, improved merging performance.\n"
    "\n"
    "Special thanks to [url=https://steamcommunity.com/profiles/76561198397581517]@Pasicou[/url] for the suggestions on the drawers' look.\n"
    "\n"
    "Source code: [url=https://github.com/Catoverflow/item-drawer]GitHub[/url]"
)
# What Steam shows to people who use it in Simplified Chinese; sent together with the text above.
TITLE_ZH = "物品抽屉"
DESCRIPTION_ZH = (
    "[h2]总之就是平衡崩坏[/h2]\n"
    "你说得对，物品抽屉完全杀死了空间管理，但也能够带来自动化的乐趣。你们自己在设置里改堆叠上限（8-无上限）权衡啦。这是为了游戏流畅度所做的必要的牺牲，对游戏来说，物品数量因为抽屉也减少了N倍。\n"
    "\n"
    "本模组仍在测试，欢迎反馈！取消订阅前请卸载所有抽屉。\n"
    "[h1]简介[/h1]\n"
    "灵感来自 MC 的抽屉模组，抽屉可以存放一定数量的同一种物品（可以在设置里修改），大幅[b]减轻后期存档卡顿[/b]，同时[b]支持料斗[/b]，尽可能兼容其他模组物品。\n"
    "[h2]抽屉合并与拆分[/h2]\n"
    "[gallery:1-stack]\n"
    "把物品拖到[b]完全相同[/b]的物品上即可生成物品抽屉，抽屉之间可以合并。按住 Alt 拖动抽屉可取出一个物品，按住 Shift 拖动可对半拆分，右键选择卸载则会取出全部并销毁抽屉（除非连接了料斗）。\n"
    "物品需要完全相同才能放进同一个抽屉，包括品质、耐久和标签等。生物、液体容器（酒例外）和带格子的物品不能放进抽屉，固定的物品不会被自动并入。\n"
    "\n"
    "启用“自动创建抽屉”选项时，[b]右键抽屉点击切换可以排除特定物品[/b]，对电池很有用。\n"
    "[h2]兼容料斗网络[/h2]\n"
    "[gallery:2-hoppers]\n"
    "拖动抽屉到进料口/出料口上（或把料斗拖到抽屉上）即可连接，再次拖动即可断开连接。如果你想自动堆叠机器的输出，推荐使用动图里的这种方法（我实在不想在没有统一接口的情况下兼容各种mod，料斗就是最好的接口）。只要抽屉连接了任意料斗，空了也不会被自动销毁。\n"
    "\n"
    "如果抽屉和进料斗同时存在，并开启了“自动合并到抽屉”选项，新物品的处理顺序是：已有抽屉 > 料斗 > 新抽屉（如果物品可以互相合并并且启用了“自动创建抽屉”）\n"
    "[h2]批量装入机器[/h2]\n"
    "[gallery:3-feed]\n"
    "把抽屉拖到能接收其中物品的机器或容器上时，会自动放入物品直到容器装满为止，兼容其他模组。\n"
    "[h2]右键装备物品[/h2]\n"
    "[gallery:6-equip]\n"
    "右键抽屉装备可以使用其中的物品，支持电子元件、金属锭、净水片等，也支持模组物品。\n"
    "[h2]合并出售[/h2]\n"
    "[gallery:4-sell]\n"
    "抽屉可以作为一件商品出售，售价等于其中物品的总价。放进橱窗时按全部物品计算吸引力。可以在设置里选择多样NPC是否接受抽屉（我真的很讨厌后期要求多样商品的NPC）。\n"
    "[h2]外观组合[/h2]\n"
    "[gallery:5-looks]\n"
    "抽屉外观的三个选项都可以在设置里自由搭配：\n"
    "- [b]边框[/b]（默认[b]仅四角[/b] / 立体边框 / 平边框 / 无）\n"
    "- [b]背景[/b]（默认[b]浅色[/b] / 深色 / 反色 / 无）\n"
    "- [b]物品[/b]（[b]重影[/b] / 默认）\n"
    "[h2]模组设置[/h2]\n"
    "自动生成抽屉、自动并入已有抽屉、Alt / Shift 直接拖拽拆分、「种类多样」顾客是否购买整个抽屉、堆叠上限（8 至 1024 或无上限）以及外观样式都可以在模组设置里自由开关和调整。\n"
    "[h2]模组联动[/h2]\n"
    "[gallery:7-compat]\n"
    "112 个酒瓶，不用一个一个点：\n"
    "- [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829069448]水瓶打印机增强[/url]打印酒瓶。\n"
    "- 装备[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3843373378]王尔德的人脉进阶[/url]的工业蓄水罐，框选灌水（[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829957165]Pen的便利性优化[/url]）。\n"
    "- [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3848227969]批量酿酒[/url]把两抽屉浆果分给每个瓶子。\n"
    "- [url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829206666]Smart Inventory Arrange[/url] 整理后并成一个抽屉。\n"
    "荧光莓图片：[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3841981172]更好的荧光梅显示[/url]；果酿评分和发酵时间：[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3828868413]物品详情[/url]。\n"
    "[h2]兼容性[/h2]\n"
    "与大部分模组兼容，例如动画里出现的[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3845689275]物品和UI动效[/url]、[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3836668350]素素的超科技催陈器[/url]、[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3829957165]Pen的便利性优化[/url]、[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3844812991]匠作工坊[/url]，[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3841981172]更好的荧光梅显示[/url]。\n"
    "\n"
    "如果有 mod 炸了请告诉我。我需要一些日志文件来排查：\n"
    "Windows:\n"
    "%USERPROFILE%\\AppData\\LocalLow\\Questing Goose Studio\\Probably Stolen\\\n"
    "Linux/Steam Deck: ~/.local/share/Steam/steamapps/compatdata/4348910/pfx/drive_c/users/steamuser/AppData/LocalLow/Questing Goose Studio/Probably Stolen/\n"
    "我需要 GameLog_<日期>_<时间>.txt, Player.log 和 mod-audit.log。大陆可以用 https://mclo.gs 来上传log，然后在评论区把链接贴给我，能上 Github 的话可以直接在上面给我开一个 issue，也可以在官方[url=https://discord.com/channels/1315752321975845004/1577509805067739136]Discord频道[/url]给我留言留日志。\n"
    "[h2]已知问题[/h2]\n"
    "- 黑市交易支持了但是没有完全支持，最好在垃圾桶里卸载抽屉，还在修。但是和[url=https://steamcommunity.com/sharedfiles/filedetails/?id=3843448218]地下交易立即刷新清单[/url]是兼容的\n"
    "- 抽屉拆分快捷键较容易和其他模组冲突，为了保证兼容性，可以在设置里关掉这些快捷键。此时双击打开抽屉仍可使用 Alt / Shift 操作里面的物品。\n"
    "- 手动拆分抽屉再把物品填入模组机器是预期行为，因为非原版机器的实现方式千差万别。推荐连接抽屉和机器內的料斗，或者戳其他模组的作者让他们支持料斗 :3\n"
    "[h2]开发方向[/h2]\n"
    "[b]性能，稳定性和模组兼容性[/b]优化。我不会给某个特定模组提供补丁，补丁必须兼容所有采用相同实现方式的模组。\n"
    "[h2]更新日志[/h2]\n"
    "[b]0.8[/b]\n"
    "- 罪证、罚款和没收现在会乘以抽屉内的物品数。\n"
    "- 「种类多样」顾客会买一整个抽屉，但是我觉得这个特性很好，所以保留了一半：你可以在设置里开启。\n"
    "- 可以右键抽屉为特定物品关闭抽屉自动生成（对电池很有效）。\n"
    "- 抽屉格子内的任意位置都可以点击。\n"
    "- 修复了在游戏正式版上报错的问题。\n"
    "- 新增外观设置与堆叠上限设置。\n"
    "- 设置页面已完整适配全部 11 种语言。\n"
    "- 移除了多余的设置。\n"
    "- 修复了其他模组物品在抽屉中不显示贴图、向机器打开的窗口内物品拖入抽屉无法放入，以及手动创建的抽屉被自动合并的问题。\n"
    "[b]0.7[/b]\n"
    "- 开启自动并入时，新放入的抽屉也会自动并入同种抽屉，优化了查找性能。\n"
    "特别感谢 [url=https://steamcommunity.com/profiles/76561198397581517]@Pasicou[/url] 在美化方面的建议。\n"
    "\n"
    "源码：[url=https://github.com/Catoverflow/item-drawer]GitHub[/url]"
)
# Sent as the item's whole tag list on every upload.
TAGS = ["QoL", "Quality of Life", "Utilities"]

HERE = os.path.dirname(os.path.abspath(__file__))
CONTENT = os.path.join(HERE, "dist", "ItemDrawer")
PREVIEW = os.path.join(HERE, "preview.png")
GALLERY = sorted(glob.glob(os.path.join(HERE, "gallery", "*.gif")) + glob.glob(os.path.join(HERE, "gallery", "*.png")), key=os.path.basename)
ID_FILE = os.path.join(HERE, "workshop_id")

VISIBILITY = {"public": 0, "friends": 1, "hidden": 2, "unlisted": 3}
CREATE_ITEM_RESULT = 3403
SUBMIT_ITEM_UPDATE_RESULT = 3404
QUERY_COMPLETED = 3401
PREVIEW_TYPE_IMAGE = 0
RESULT_NAMES = {
    1: "OK", 2: "Fail", 8: "InvalidParam", 9: "FileNotFound", 15: "AccessDenied", 16: "Timeout",
    17: "Banned", 21: "NotLoggedOn", 24: "InsufficientPrivilege", 25: "LimitExceeded",
    33: "DuplicateName", 54: "LockingFailed",
}
UPDATE_STATUS = {1: "preparing config", 2: "preparing content", 3: "uploading content",
                 4: "uploading preview", 5: "committing changes"}
NEEDED = ["SteamAPI_RunCallbacks", "SteamAPI_Shutdown", "SteamAPI_ISteamUGC_CreateItem",
          "SteamAPI_ISteamUGC_StartItemUpdate", "SteamAPI_ISteamUGC_SetItemTags",
          "SteamAPI_ISteamUGC_SubmitItemUpdate", "SteamAPI_ISteamUtils_IsAPICallCompleted",
          "SteamAPI_ISteamUtils_GetAPICallResult", "SteamAPI_ISteamUGC_AddItemPreviewFile",
          "SteamAPI_ISteamUGC_UpdateItemPreviewFile", "SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest",
          "SteamAPI_ISteamUGC_SetReturnAdditionalPreviews", "SteamAPI_ISteamUGC_SendQueryUGCRequest",
          "SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews", "SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview",
          "SteamAPI_ISteamUGC_ReleaseQueryUGCRequest"]


# Steam's structures are packed to 4 bytes on Linux.
class StringArray(ctypes.Structure):
    _pack_ = 4
    _layout_ = "ms"
    _fields_ = [("strings", ctypes.POINTER(ctypes.c_char_p)), ("count", ctypes.c_int32)]


class CreateItemResult(ctypes.Structure):
    _pack_ = 4
    _layout_ = "ms"
    _fields_ = [("result", ctypes.c_int32), ("file_id", ctypes.c_uint64), ("needs_agreement", ctypes.c_bool)]


class SubmitItemUpdateResult(ctypes.Structure):
    _pack_ = 4
    _layout_ = "ms"
    _fields_ = [("result", ctypes.c_int32), ("needs_agreement", ctypes.c_bool), ("file_id", ctypes.c_uint64)]


class ItemDetails(ctypes.Structure):
    """The start of Steam's SteamUGCDetails_t, as far as the visibility; the buffer is longer than this."""
    _pack_ = 4
    _layout_ = "ms"
    _fields_ = [("file_id", ctypes.c_uint64), ("result", ctypes.c_int32), ("file_type", ctypes.c_int32),
                ("creator_app", ctypes.c_uint32), ("consumer_app", ctypes.c_uint32), ("title", ctypes.c_char * 129),
                ("description", ctypes.c_char * 8000), ("owner", ctypes.c_uint64), ("created", ctypes.c_uint32),
                ("updated", ctypes.c_uint32), ("added", ctypes.c_uint32), ("visibility", ctypes.c_int32),
                ("rest", ctypes.c_char * 16384)]


class QueryCompleted(ctypes.Structure):
    _pack_ = 4
    _layout_ = "ms"
    _fields_ = [("handle", ctypes.c_uint64), ("result", ctypes.c_int32), ("returned", ctypes.c_uint32),
                ("matching", ctypes.c_uint32), ("cached", ctypes.c_bool), ("cursor", ctypes.c_char * 256)]


def fail(message):
    print("error: " + message, file=sys.stderr)
    sys.exit(1)


def load_library():
    """The newest 64-bit libsteam_api.so that has everything this script calls."""
    candidates = []
    if os.environ.get("STEAM_API_LIB"):
        candidates.append(os.environ["STEAM_API_LIB"])
    else:
        common = os.path.expanduser("~/.local/share/Steam/steamapps/common")
        candidates += sorted(glob.glob(os.path.join(common, "**", "libsteam_api.so"), recursive=True))
    best = None
    for path in candidates:
        try:
            lib = ctypes.CDLL(path)
        except OSError:
            continue  # 32-bit copy, or not loadable
        if not all(hasattr(lib, name) for name in NEEDED) or not interface(lib, "SteamUtils"):
            continue
        version = interface_version(lib, "SteamUGC")
        if version and (best is None or version > best[0]):
            best = (version, lib, path)
    if best is None:
        fail("no usable 64-bit libsteam_api.so found; set STEAM_API_LIB to one")
    return best[1], best[2]


def interface_version(lib, name):
    """The newest version of an interface the library exports, e.g. 21 for SteamAPI_SteamUGC_v021."""
    for version in range(40, 0, -1):
        if hasattr(lib, "SteamAPI_%s_v%03d" % (name, version)):
            return version
    return 0


def interface(lib, name):
    version = interface_version(lib, name)
    if not version:
        return None
    accessor = getattr(lib, "SteamAPI_%s_v%03d" % (name, version))
    accessor.restype = ctypes.c_void_p
    accessor.argtypes = []
    return accessor


def declare(lib):
    p, u32, u64, text = ctypes.c_void_p, ctypes.c_uint32, ctypes.c_uint64, ctypes.c_char_p
    lib.SteamAPI_RunCallbacks.restype = None
    lib.SteamAPI_Shutdown.restype = None
    lib.SteamAPI_ISteamUGC_CreateItem.restype = u64
    lib.SteamAPI_ISteamUGC_CreateItem.argtypes = [p, u32, ctypes.c_int]
    lib.SteamAPI_ISteamUGC_StartItemUpdate.restype = u64
    lib.SteamAPI_ISteamUGC_StartItemUpdate.argtypes = [p, u32, u64]
    for name in ("Title", "Description", "Content", "Preview"):
        setter = getattr(lib, "SteamAPI_ISteamUGC_SetItem" + name)
        setter.restype = ctypes.c_bool
        setter.argtypes = [p, u64, text]
    lib.SteamAPI_ISteamUGC_SetItemUpdateLanguage.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_SetItemUpdateLanguage.argtypes = [p, u64, text]
    lib.SteamAPI_ISteamUGC_SetItemVisibility.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_SetItemVisibility.argtypes = [p, u64, ctypes.c_int]
    # Newer libraries take a fourth "allow admin tags" flag; older ones ignore the extra argument.
    lib.SteamAPI_ISteamUGC_SetItemTags.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_SetItemTags.argtypes = [p, u64, ctypes.POINTER(StringArray), ctypes.c_bool]
    lib.SteamAPI_ISteamUGC_SubmitItemUpdate.restype = u64
    lib.SteamAPI_ISteamUGC_SubmitItemUpdate.argtypes = [p, u64, text]
    lib.SteamAPI_ISteamUGC_GetItemUpdateProgress.restype = ctypes.c_int
    lib.SteamAPI_ISteamUGC_GetItemUpdateProgress.argtypes = [p, u64, ctypes.POINTER(u64), ctypes.POINTER(u64)]
    lib.SteamAPI_ISteamUGC_AddItemPreviewFile.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_AddItemPreviewFile.argtypes = [p, u64, text, ctypes.c_int]
    lib.SteamAPI_ISteamUGC_UpdateItemPreviewFile.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_UpdateItemPreviewFile.argtypes = [p, u64, u32, text]
    lib.SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest.restype = u64
    lib.SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest.argtypes = [p, ctypes.POINTER(u64), u32]
    lib.SteamAPI_ISteamUGC_SetReturnAdditionalPreviews.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_SetReturnAdditionalPreviews.argtypes = [p, u64, ctypes.c_bool]
    lib.SteamAPI_ISteamUGC_SendQueryUGCRequest.restype = u64
    lib.SteamAPI_ISteamUGC_SendQueryUGCRequest.argtypes = [p, u64]
    lib.SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews.restype = u32
    lib.SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews.argtypes = [p, u64, u32]
    lib.SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview.argtypes = [p, u64, u32, u32, ctypes.c_char_p, u32, ctypes.c_char_p, u32,
                                                                    ctypes.POINTER(ctypes.c_int)]
    lib.SteamAPI_ISteamUGC_SetReturnLongDescription.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_SetReturnLongDescription.argtypes = [p, u64, ctypes.c_bool]
    lib.SteamAPI_ISteamUGC_SetLanguage.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_SetLanguage.argtypes = [p, u64, text]
    lib.SteamAPI_ISteamUGC_GetQueryUGCResult.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_GetQueryUGCResult.argtypes = [p, u64, u32, ctypes.POINTER(ItemDetails)]
    lib.SteamAPI_ISteamUGC_ReleaseQueryUGCRequest.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUGC_ReleaseQueryUGCRequest.argtypes = [p, u64]
    lib.SteamAPI_ISteamUtils_IsAPICallCompleted.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUtils_IsAPICallCompleted.argtypes = [p, u64, ctypes.POINTER(ctypes.c_bool)]
    lib.SteamAPI_ISteamUtils_GetAPICallResult.restype = ctypes.c_bool
    lib.SteamAPI_ISteamUtils_GetAPICallResult.argtypes = [p, u64, p, ctypes.c_int, ctypes.c_int, ctypes.POINTER(ctypes.c_bool)]


def start_steam(lib):
    os.environ["SteamAppId"] = str(APP_ID)
    os.environ["SteamGameId"] = str(APP_ID)
    if hasattr(lib, "SteamAPI_InitFlat"):
        message = ctypes.create_string_buffer(1024)
        lib.SteamAPI_InitFlat.restype = ctypes.c_int
        ok = lib.SteamAPI_InitFlat(message) == 0
        detail = message.value.decode("utf-8", "replace")
    else:
        init = getattr(lib, "SteamAPI_InitSafe", None) or lib.SteamAPI_Init
        init.restype = ctypes.c_bool
        ok, detail = bool(init()), ""
    if not ok:
        fail("could not connect to Steam (%s). Is the Steam client running and logged in, "
             "and does the account own the game?" % (detail or "no detail given"))


def wait_for_logon(lib, seconds=30):
    """Right after connecting, Steam can still report the user as not logged on for a moment,
    and uploads sent in that window are refused. Runs callbacks until it says otherwise."""
    accessor = interface(lib, "SteamUser")
    logged_on = getattr(lib, "SteamAPI_ISteamUser_BLoggedOn", None)
    if accessor is None or logged_on is None:
        time.sleep(2)
        return
    logged_on.restype = ctypes.c_bool
    logged_on.argtypes = [ctypes.c_void_p]
    user = accessor()
    deadline = time.time() + seconds
    while time.time() < deadline:
        lib.SteamAPI_RunCallbacks()
        if user and logged_on(user):
            return
        time.sleep(0.1)
    fail("the Steam client is running but not connected to Steam. Logging in with steamcmd "
         "replaces the client's session and leaves it offline; choose Steam > Go Online "
         "(or restart Steam) and run this again.")


def pump(lib, seconds):
    deadline = time.time() + seconds
    while time.time() < deadline:
        lib.SteamAPI_RunCallbacks()
        time.sleep(0.1)


def wait(lib, utils, call, result, callback_id, progress=None):
    """Runs Steam's callbacks until the call finishes, then reads its result structure."""
    failed = ctypes.c_bool(False)
    deadline = time.time() + 1800
    last = None
    while not lib.SteamAPI_ISteamUtils_IsAPICallCompleted(utils, call, ctypes.byref(failed)):
        if time.time() > deadline:
            fail("Steam did not answer within 30 minutes")
        if progress is not None:
            status = progress()
            if status != last and status:
                print("  " + status)
                last = status
        lib.SteamAPI_RunCallbacks()
        time.sleep(0.1)
    size = ctypes.sizeof(result)
    if not lib.SteamAPI_ISteamUtils_GetAPICallResult(utils, call, ctypes.byref(result), size, callback_id, ctypes.byref(failed)) or failed.value:
        fail("Steam reported that the request failed before giving a result")
    return result


def result_name(code):
    return "%d (%s)" % (code, RESULT_NAMES.get(code, "see EResult in the Steamworks documentation"))


def gallery_on_steam(lib, ugc, utils, item):
    """The gallery pictures Steam has for the item, in order, as (address, original file name).
    The thumbnail is not one of them."""
    ids = (ctypes.c_uint64 * 1)(item)
    query = lib.SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest(ugc, ids, 1)
    try:
        lib.SteamAPI_ISteamUGC_SetReturnAdditionalPreviews(ugc, query, True)
        call = lib.SteamAPI_ISteamUGC_SendQueryUGCRequest(ugc, query)
        done = wait(lib, utils, call, QueryCompleted(), QUERY_COMPLETED)
        if done.result != 1 or done.returned < 1:
            fail("could not read the item from Steam: " + result_name(done.result))
        pictures = []
        for index in range(lib.SteamAPI_ISteamUGC_GetQueryUGCNumAdditionalPreviews(ugc, query, 0)):
            address, name, kind = ctypes.create_string_buffer(1024), ctypes.create_string_buffer(1024), ctypes.c_int(0)
            if lib.SteamAPI_ISteamUGC_GetQueryUGCAdditionalPreview(ugc, query, 0, index, address, 1024, name, 1024, ctypes.byref(kind)):
                pictures.append((address.value.decode("utf-8", "replace"), name.value.decode("utf-8", "replace")))
        return pictures
    finally:
        lib.SteamAPI_ISteamUGC_ReleaseQueryUGCRequest(ugc, query)


def visibility_on_steam(lib, ugc, utils, item):
    """Who can see the item, as Steam has it: one of VISIBILITY's names."""
    ids = (ctypes.c_uint64 * 1)(item)
    query = lib.SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest(ugc, ids, 1)
    try:
        call = lib.SteamAPI_ISteamUGC_SendQueryUGCRequest(ugc, query)
        done = wait(lib, utils, call, QueryCompleted(), QUERY_COMPLETED)
        details = ItemDetails()
        if done.result != 1 or done.returned < 1 or not lib.SteamAPI_ISteamUGC_GetQueryUGCResult(ugc, query, 0, ctypes.byref(details)):
            fail("could not read the item from Steam: " + result_name(done.result))
        names = {number: name for name, number in VISIBILITY.items()}
        return "%s, title \"%s\"" % (names.get(details.visibility, "unknown (%d)" % details.visibility), details.title.decode("utf-8", "replace"))
    finally:
        lib.SteamAPI_ISteamUGC_ReleaseQueryUGCRequest(ugc, query)


def text_on_steam(lib, ugc, utils, item, language):
    """The item's title and description as Steam has them in one language ("english", "schinese")."""
    ids = (ctypes.c_uint64 * 1)(item)
    query = lib.SteamAPI_ISteamUGC_CreateQueryUGCDetailsRequest(ugc, ids, 1)
    try:
        lib.SteamAPI_ISteamUGC_SetLanguage(ugc, query, language.encode("utf-8"))
        lib.SteamAPI_ISteamUGC_SetReturnLongDescription(ugc, query, True)
        call = lib.SteamAPI_ISteamUGC_SendQueryUGCRequest(ugc, query)
        done = wait(lib, utils, call, QueryCompleted(), QUERY_COMPLETED)
        details = ItemDetails()
        if done.result != 1 or done.returned < 1 or not lib.SteamAPI_ISteamUGC_GetQueryUGCResult(ugc, query, 0, ctypes.byref(details)):
            fail("could not read the item from Steam: " + result_name(done.result))
        return details.title.decode("utf-8", "replace"), details.description.decode("utf-8", "replace")
    finally:
        lib.SteamAPI_ISteamUGC_ReleaseQueryUGCRequest(ugc, query)


def plain(text):
    """A description as Steam hands it back: without its formatting marks, spaces evened out."""
    return " ".join(re.sub(r"\[/?[a-z*]+(=[^\]]*)?\]", " ", text).split())


def with_pictures(text, pictures):
    """The description with each "[gallery:NAME]" line turned into the picture Steam has under that name.
    If Steam's names do not match the local ones but the count does, the pictures are taken in order."""
    local = [os.path.splitext(os.path.basename(path))[0] for path in GALLERY]
    addresses = {os.path.splitext(os.path.basename(name))[0]: address for address, name in pictures if address}
    if len(pictures) == len(local) and not all(name in addresses for name in local):
        addresses = {name: address for name, (address, _) in zip(local, pictures) if address}
    lines = []
    for line in text.split("\n"):
        if line.startswith("[gallery:") and line.endswith("]"):
            address = addresses.get(line[len("[gallery:"):-1])
            if address:
                lines.append("[img]%s[/img]" % address)
            continue
        lines.append(line)
    return "\n".join(lines)


def game_running():
    try:
        return subprocess.run(["pgrep", "-f", "Probably Stolen.exe"], stdout=subprocess.DEVNULL).returncode == 0
    except OSError:
        return False


def read_id():
    try:
        return int(open(ID_FILE).read().strip() or "0")
    except (OSError, ValueError):
        return 0


def main():
    parser = argparse.ArgumentParser(description="Publish the mod to the Steam Workshop.")
    parser.add_argument("note", nargs="?", default="", help="change note shown on the item's page")
    parser.add_argument("--check", action="store_true", help="connect to Steam and stop; nothing is uploaded")
    parser.add_argument("--tags-only", action="store_true", help="only set the tags of the existing item")
    parser.add_argument("--text", action="store_true", help="also send the title and description")
    parser.add_argument("--text-only", action="store_true",
                        help="send only the title and description, English and Simplified Chinese; nothing is built or uploaded")
    parser.add_argument("--content-only", action="store_true",
                        help="send only the mod's files and the change note; leave the preview, tags, text and visibility as they are on Steam")
    parser.add_argument("--gallery", action="store_true",
                        help="only send the gallery pictures again: a picture Steam has under the same file name is replaced in its place, any other is added")
    parser.add_argument("--new-pictures", action="store_true",
                        help="as --gallery, but only add the pictures Steam does not have yet; the others are not sent")
    parser.add_argument("--picture", metavar="NAME",
                        help="as --gallery, but only send gallery/NAME (with or without its ending)")
    parser.add_argument("--preview-only", action="store_true",
                        help="send only preview.png, the item's thumbnail; nothing is built and nothing else changes")
    group = parser.add_mutually_exclusive_group()
    for name in VISIBILITY:
        group.add_argument("--" + name, dest="visibility", action="store_const", const=name)
    args = parser.parse_args()
    args.gallery = args.gallery or args.new_pictures or bool(args.picture)
    if args.picture and not any(args.picture in (os.path.basename(p), os.path.splitext(os.path.basename(p))[0]) for p in GALLERY):
        fail("no picture %s in %s" % (args.picture, os.path.join(HERE, "gallery")))

    lib, path = load_library()
    declare(lib)
    print("Steam API library: " + path)
    item = read_id()
    if args.content_only and (not item or args.tags_only or args.text or args.visibility or args.gallery):
        fail("--content-only updates an existing item and takes no other option but --text-only")
    if args.gallery and (not item or args.tags_only or args.visibility):
        fail("--gallery updates an existing item and takes no other option but --text")
    if args.text_only and (not item or args.tags_only or args.text or args.visibility or args.gallery):
        fail("--text-only updates an existing item and takes no other option but --content-only")
    if args.preview_only and (not item or args.note or args.tags_only or args.text or args.text_only or args.content_only
                              or args.visibility or args.gallery):
        fail("--preview-only updates an existing item and takes no other option")
    if args.preview_only and not os.path.isfile(PREVIEW):
        fail("no " + PREVIEW)
    if args.gallery and not GALLERY:
        fail("no pictures in " + os.path.join(HERE, "gallery"))
    # Steam answers LimitExceeded to an update that carries a picture of 1 MB or more.
    for picture in [PREVIEW] + GALLERY:
        if os.path.isfile(picture) and os.path.getsize(picture) >= 1000000:
            fail("%s is %d bytes; Steam takes pictures under 1 MB" % (os.path.basename(picture), os.path.getsize(picture)))
    if args.tags_only and not item:
        fail("--tags-only needs an existing item; put its id in " + ID_FILE)
    if not args.check and not args.tags_only and not args.preview_only and (args.text or not args.gallery) and (args.content_only or not args.text_only):
        subprocess.run([os.path.join(HERE, "build.sh")], check=True)

    # This script connects to Steam as the game. Done while the game itself runs, Steam sees a
    # second session start and end and asks about Steam Cloud conflicts on the save files.
    if game_running() and not os.environ.get("ALLOW_GAME_RUNNING"):
        fail("the game is running; close it first (connecting to Steam as the game while it runs "
             "makes Steam report cloud save conflicts). Set ALLOW_GAME_RUNNING=1 to go ahead anyway.")

    start_steam(lib)
    try:
        ugc = interface(lib, "SteamUGC")()
        utils = interface(lib, "SteamUtils")()
        if not ugc or not utils:
            fail("Steam did not provide its Workshop interface")
        wait_for_logon(lib)
        if args.check:
            print("Connected to Steam and logged on. Item id: %s. Tags that would be set: %s" % (item or "none yet", ", ".join(TAGS)))
            if item:
                print("On Steam: visibility " + visibility_on_steam(lib, ugc, utils, item))
                pictures = gallery_on_steam(lib, ugc, utils, item)
                for address, name in pictures:
                    print("Gallery picture on Steam: %s  %s" % (name or "(no name)", address))
                # Has the text been edited on the item's page since this script last sent it?
                for language, title, description in (("english", TITLE, DESCRIPTION), ("schinese", TITLE_ZH, DESCRIPTION_ZH)):
                    live_title, live = text_on_steam(lib, ugc, utils, item, language)
                    same = live_title == title and plain(live) == plain(with_pictures(description, pictures))
                    print("Text on Steam (%s): %s" % (language, "as in this script" if same else "DIFFERENT from this script"))
                    if not same:
                        print("  title: " + live_title)
                        print("  " + live.replace("\n", "\n  "))
            return

        created = False
        if not item:
            print("Creating a new Workshop item...")
            call = lib.SteamAPI_ISteamUGC_CreateItem(ugc, APP_ID, 0)
            made = wait(lib, utils, call, CreateItemResult(), CREATE_ITEM_RESULT)
            if made.result != 1:
                fail("Steam refused to create the item: " + result_name(made.result))
            item, created = made.file_id, True
            with open(ID_FILE, "w") as f:
                f.write("%d\n" % item)
            print("Created item %d (saved to workshop_id)" % item)

        strings = (ctypes.c_char_p * len(TAGS))(*[tag.encode("utf-8") for tag in TAGS])
        tags = StringArray(strings, len(TAGS))
        visibility = args.visibility or ("hidden" if created else None)
        sends_text = (created or args.text or args.text_only) and not args.tags_only
        sends_gallery = bool(GALLERY) and (created or args.gallery)
        # What Steam has now: the pictures to replace, and their addresses for the description.
        on_steam = [] if created else gallery_on_steam(lib, ugc, utils, item)

        def progress_of(handle):
            def progress():
                done, total = ctypes.c_uint64(0), ctypes.c_uint64(0)
                status = lib.SteamAPI_ISteamUGC_GetItemUpdateProgress(ugc, handle, ctypes.byref(done), ctypes.byref(total))
                return UPDATE_STATUS.get(status)
            return progress

        def finish(handle, note=b""):
            call = lib.SteamAPI_ISteamUGC_SubmitItemUpdate(ugc, handle, note)
            return wait(lib, utils, call, SubmitItemUpdateResult(), SUBMIT_ITEM_UPDATE_RESULT, progress_of(handle))

        def set_text(handle, title, description, pictures):
            lib.SteamAPI_ISteamUGC_SetItemTitle(ugc, handle, title.encode("utf-8"))
            lib.SteamAPI_ISteamUGC_SetItemDescription(ugc, handle, with_pictures(description, pictures).encode("utf-8"))

        def set_gallery(handle):
            # A picture Steam has under the same file name is replaced where it stands (the page's
            # order is the owner's and differs from the name order here); any other is added.
            places = {name: index for index, (_, name) in enumerate(on_steam)}
            sent = added = 0
            for picture in GALLERY:
                index = places.get(os.path.basename(picture))
                if index is not None and args.new_pictures:
                    continue
                if args.picture and args.picture not in (os.path.basename(picture), os.path.splitext(os.path.basename(picture))[0]):
                    continue
                sent += 1
                if index is not None:
                    ok = lib.SteamAPI_ISteamUGC_UpdateItemPreviewFile(ugc, handle, index, picture.encode("utf-8"))
                else:
                    ok = lib.SteamAPI_ISteamUGC_AddItemPreviewFile(ugc, handle, picture.encode("utf-8"), PREVIEW_TYPE_IMAGE)
                    added += 1
                if not ok:
                    fail("Steam rejected the gallery picture " + os.path.basename(picture))
            return "%d gallery picture(s), %d of them new" % (sent, added)

        def submit():
            handle = lib.SteamAPI_ISteamUGC_StartItemUpdate(ugc, APP_ID, item)
            sent = []
            if args.preview_only:
                if not lib.SteamAPI_ISteamUGC_SetItemPreview(ugc, handle, PREVIEW.encode("utf-8")):
                    fail("Steam rejected the preview image")
                print("Uploading: preview image only")
                return finish(handle)
            if args.content_only:
                lib.SteamAPI_ISteamUGC_SetItemContent(ugc, handle, CONTENT.encode("utf-8"))
                if args.text_only:
                    set_text(handle, TITLE, DESCRIPTION, on_steam)
                print("Uploading: content" + (", title and description" if args.text_only else " only"))
                return finish(handle, args.note.encode("utf-8"))
            if args.text_only:
                set_text(handle, TITLE, DESCRIPTION, on_steam)
                print("Uploading: title and description only")
                return finish(handle)
            if args.gallery and not args.text:
                print("Uploading: " + set_gallery(handle))
                return finish(handle)
            if not args.tags_only:
                if created or args.text:
                    set_text(handle, TITLE, DESCRIPTION, on_steam)
                    sent.append("title and description")
                lib.SteamAPI_ISteamUGC_SetItemContent(ugc, handle, CONTENT.encode("utf-8"))
                sent.append("content")
                if os.path.isfile(PREVIEW):
                    lib.SteamAPI_ISteamUGC_SetItemPreview(ugc, handle, PREVIEW.encode("utf-8"))
                    sent.append("preview image")
                if sends_gallery:
                    sent.append(set_gallery(handle))
                if visibility:
                    if not lib.SteamAPI_ISteamUGC_SetItemVisibility(ugc, handle, VISIBILITY[visibility]):
                        fail("Steam rejected the visibility " + visibility)
                    sent.append("visibility " + visibility)
            if not lib.SteamAPI_ISteamUGC_SetItemTags(ugc, handle, ctypes.byref(tags), False):
                fail("Steam rejected the tag list: " + ", ".join(TAGS))
            sent.append("tags " + ", ".join(TAGS))
            print("Uploading: " + "; ".join(sent))
            return finish(handle, args.note.encode("utf-8"))

        outcome = submit()
        for _ in range(2):
            if outcome.result != 21:
                break
            # NotLoggedOn: this connection was not ready yet. Give it a moment and send it again.
            print("  Steam was not ready (NotLoggedOn); trying again in a few seconds")
            pump(lib, 5)
            outcome = submit()
        if outcome.result != 1:
            fail("Steam refused the update: " + result_name(outcome.result))
        print("Item: https://steamcommunity.com/sharedfiles/filedetails/?id=%d" % item)

        pictures = on_steam
        if sends_text and sends_gallery:
            # The description shows the gallery pictures, whose addresses exist only now.
            for _ in range(20):
                pictures = gallery_on_steam(lib, ugc, utils, item)
                if len(pictures) >= len(GALLERY) and all(address for address, _ in pictures):
                    break
                pump(lib, 3)
            for address, name in pictures:
                print("  gallery picture: %s  %s" % (name or "(no name)", address))
            if len(pictures) < len(GALLERY):
                print("  Steam lists %d of %d gallery pictures; the description is sent without the missing ones "
                      "(run --text-only later)" % (len(pictures), len(GALLERY)))
            handle = lib.SteamAPI_ISteamUGC_StartItemUpdate(ugc, APP_ID, item)
            set_text(handle, TITLE, DESCRIPTION, pictures)
            print("Uploading: description with the gallery pictures")
            english = finish(handle)
            if english.result != 1:
                fail("Steam refused the description: " + result_name(english.result))
        if sends_text:
            # An update carries text for one language; the ones above were the item's main (English) text.
            handle = lib.SteamAPI_ISteamUGC_StartItemUpdate(ugc, APP_ID, item)
            lib.SteamAPI_ISteamUGC_SetItemUpdateLanguage(ugc, handle, b"schinese")
            set_text(handle, TITLE_ZH, DESCRIPTION_ZH, pictures)
            print("Uploading: Simplified Chinese title and description")
            chinese = finish(handle)
            if chinese.result != 1:
                fail("Steam refused the Chinese text: " + result_name(chinese.result))
        print("Done: https://steamcommunity.com/sharedfiles/filedetails/?id=%d" % item)
        if outcome.needs_agreement:
            print("The item stays hidden from others until you accept the Workshop agreement: "
                  "https://steamcommunity.com/sharedfiles/workshoplegalagreement")
    finally:
        lib.SteamAPI_Shutdown()


if __name__ == "__main__":
    main()
