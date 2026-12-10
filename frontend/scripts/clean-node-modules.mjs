#!/usr/bin/env node
// 全新安装的第二步，接在 pnpm clean 之后：pnpm clean 只删它装进去的依赖，工具留在 node_modules 里的缓存（.vite、.vitest-cache、.cache 等）还在
// 这里把根目录与各工作区包剩下的 node_modules 整个删掉，下一次安装从空目录开始
import { existsSync, readdirSync, rmSync } from 'node:fs'
import { dirname, join, relative, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const PROJECTS = [
  ROOT,
  ...readdirSync(join(ROOT, 'packages'), { withFileTypes: true })
    .filter(entry => entry.isDirectory())
    .map(entry => join(ROOT, 'packages', entry.name)),
]

for (const project of PROJECTS) {
  const dir = join(project, 'node_modules')
  if (!existsSync(dir))
    continue
  rmSync(dir, { recursive: true, force: true })
  console.log(`[clean] 已删除 ${relative(ROOT, dir).replaceAll('\\', '/')}`)
}
