#!/usr/bin/env node
// 玻璃动图（新版欢迎页的章节屏、关于页的产品卡片）：Blender 渲出带底色的帧 → 抠成透明底 → 压成 AVIF
// 每个场景每个主题出三份：<名>-intro.avif 组装段（只播一次）、<名>.avif 旋转段（无缝循环）、<名>-still.avif 拼好后的静帧
// 用法：node build-glass.mjs [--encode] [场景…]，场景是 layers、pillars、panels、cube，缺省四个都出，明暗各一份
// --encode 只拿 WORK 里抠好的帧重新压缩，不重渲（调压缩参数时用）
// BLENDER、FFMPEG 指向可执行文件（缺省从 PATH 找），WORK 放中间帧（缺省系统临时目录下的 xihan-glass-art）
// 一段 144 帧（组装 72、旋转 72），带 OptiX 的显卡上约十三分钟
import { spawnSync } from 'node:child_process'
import { mkdirSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join } from 'node:path'
import process from 'node:process'
import { fileURLToPath } from 'node:url'

const HERE = dirname(fileURLToPath(import.meta.url))
const BLENDER = process.env.BLENDER ?? 'blender'
const FFMPEG = process.env.FFMPEG ?? 'ffmpeg'
const WORK = process.env.WORK ?? join(tmpdir(), 'xihan-glass-art')
const ENCODE_ONLY = process.argv.includes('--encode')
const NAMED = process.argv.slice(2).filter(arg => arg !== '--encode')
const SCENES = NAMED.length > 0
  ? NAMED
  : ['layers', 'pillars', 'panels', 'cube']
// 组装段的帧数，与 render-glass.py 的 INTRO 一致；之后的帧都是旋转段
const INTRO = 72

// AVIF 的颜色与透明通道各是一路 AV1，都是有损压缩；WebP 的透明通道只能无损，同画质要大好几倍
// 暗色版的透明通道就是整张图的亮度，码率的大头在它：取 40，再低肉眼看不出差别，体积却要多四分之一
const TAG = 'setparams=colorspace=bt709:color_primaries=bt709:color_trc=iec61966-2-1'
const SPLIT = `[0]format=rgba,split[c][a];[c]scale=out_color_matrix=bt709:out_range=tv,format=yuv420p,${TAG}:range=tv[cc];[a]alphaextract,format=gray,${TAG}:range=pc[aa]`
const AV1 = [
  '-map',
  '[cc]',
  '-map',
  '[aa]',
  '-c:v',
  'libaom-av1',
  '-cpu-used',
  '4',
  '-row-mt',
  '1',
  '-b:v',
  '0',
  '-crf:v:0',
  '42',
  '-crf:v:1',
  '40',
]

/** 报一条进度 */
function step(name, what) {
  process.stdout.write(`[glass] ${name}：${what}\n`)
}

/** 同步跑一个外部程序，只透出它的错误输出；退出码不是 0 就中止整个脚本 */
function run(command, args) {
  const result = spawnSync(command, args, {
    stdio: ['ignore', 'ignore', 'inherit'],
  })
  if (result.status !== 0)
    throw new Error(`${command} 退出码 ${result.status ?? result.error?.message}`)
}

/** 把一段帧压成 AVIF；loop 是播放次数，0 为无限循环 */
function encode(input, output, options) {
  run(FFMPEG, [
    '-v',
    'error',
    '-y',
    ...input,
    '-filter_complex',
    SPLIT,
    ...AV1,
    ...options,
    join(HERE, output),
  ])
}

/** 先渲出带底色的帧，再抠成透明底；上次留下的中间帧先清掉 */
function render(scene, theme, name, raw, keyed) {
  rmSync(join(WORK, name), { recursive: true, force: true })
  mkdirSync(raw, { recursive: true })
  step(name, '渲染')
  run(BLENDER, [
    '-b',
    '-P',
    join(HERE, 'render-glass.py'),
    '--',
    scene,
    theme,
    raw,
    'anim',
  ])
  step(name, '抠底')
  run(BLENDER, [
    '-b',
    '-P',
    join(HERE, 'key-glass.py'),
    '--',
    theme,
    raw,
    keyed,
  ])
}

for (const scene of SCENES) {
  for (const theme of ['dark', 'light']) {
    const name = `${scene}-${theme}`
    const raw = join(WORK, name, 'raw')
    const keyed = join(WORK, name, 'keyed')
    const frames = join(keyed, `${name}-%03d.png`)
    if (!ENCODE_ONLY)
      render(scene, theme, name, raw, keyed)
    step(name, '压缩')
    encode(['-framerate', '24', '-i', frames], `${name}-intro.avif`, [
      '-frames:v',
      String(INTRO),
      '-loop',
      '1',
    ])
    encode([
      '-framerate',
      '24',
      '-start_number',
      String(INTRO + 1),
      '-i',
      frames,
    ], `${name}.avif`, ['-loop', '0'])
    encode([
      '-start_number',
      String(INTRO + 1),
      '-i',
      frames,
    ], `${name}-still.avif`, [
      '-frames:v',
      '1',
      '-still-picture',
      '1',
    ])
  }
}
