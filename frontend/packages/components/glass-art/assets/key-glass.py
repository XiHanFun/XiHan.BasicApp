# Copyright (c) 2021-Present XiHanFun and contributors.
# Licensed under the MIT License. See LICENSE in the project root for license information.

# 把 render-glass.py 渲出的带底色的帧抠成透明底（直通 alpha 的 PNG），由 build-glass.mjs 接着压成 AVIF
# 玻璃几乎是透明的，样子全在折射与反射出的亮边上：直接渲透明底，玻璃要么透出空背景发黑，要么连亮边一起丢掉；
# 所以先在纯黑或纯白的摄影棚里渲出完整的玻璃，再按亮度或暗度算出每个像素该多不透明
# 用法：blender -b -P key-glass.py -- <dark|light> <帧目录> <输出目录>
# 暗色版按亮度取不透明度（黑底即透明，叠在深色底上同滤色）；
# 亮色版按暗度取（白底即透明，叠在浅色底上同正片叠底），白玻璃偏离底色少，不透明度再放大 1.8 倍免得发虚
import bpy
import os
import sys
import numpy as np

argv = sys.argv[sys.argv.index('--') + 1:]
THEME = argv[0]
SOURCE = argv[1]
OUT = argv[2]
LIGHT_GAIN = 1.8
# 近乎透明的归零：背景在相邻帧之间完全一样
ALPHA_FLOOR = 4 / 255
# 颜色 = 原色 ÷ 覆盖度，覆盖度很小时会把渲染噪点放大成满饱和的杂色，编码器要花大量码率去存；
# 覆盖度在这以下的颜色按比例拉向中性色（暗色版白、亮色版黑），叠出来只差几个百分点，且只在本来就很淡的地方
SMOOTH_BELOW = 0.25

os.makedirs(OUT, exist_ok=True)
for name in sorted(n for n in os.listdir(SOURCE) if n.endswith('.png')):
    source = bpy.data.images.load(os.path.join(SOURCE, name))
    width, height = source.size
    px = np.array(source.pixels[:], dtype=np.float32).reshape(-1, 4)
    bpy.data.images.remove(source)
    rgb = px[:, :3]
    if THEME == 'dark':
        coverage = rgb.max(axis=1)
        alpha = coverage
        color = rgb
    else:
        floor = rgb.min(axis=1)
        coverage = 1.0 - floor
        alpha = np.clip(coverage * LIGHT_GAIN, 0.0, 1.0)
        color = rgb - floor[:, None]
    alpha = np.where(alpha < ALPHA_FLOOR, 0.0, alpha)
    safe = np.maximum(coverage, 1e-4)[:, None]
    straight = np.clip(color / safe, 0.0, 1.0)
    neutral = 1.0 if THEME == 'dark' else 0.0
    weight = np.clip(coverage / SMOOTH_BELOW, 0.0, 1.0)[:, None]
    straight = straight * weight + neutral * (1.0 - weight)
    straight = np.where(alpha[:, None] > 0, straight, 0.0)
    out = np.concatenate([np.clip(straight, 0.0, 1.0), alpha[:, None]], axis=1)
    # 新建一张图来写：在载入的图上改透明方式会从磁盘重读，改过的像素就丢了
    keyed = bpy.data.images.new(name, width, height, alpha=True)
    keyed.pixels[:] = out.ravel()
    keyed.filepath_raw = os.path.join(OUT, name)
    keyed.file_format = 'PNG'
    keyed.save()
    bpy.data.images.remove(keyed)
