#!/usr/bin/env node
// 单测运行器：本机一次只跑一个包或模块，不提供全量入口
// 用法：pnpm test components                    跑 packages/components 的单测
//       pnpm test modules/files                 packages 与 modules 重名的包写全，不重名的只写名字
//       pnpm test identity -- -t 新增           -- 之后的参数原样交给 vitest
//       pnpm test:watch identity                改动后重跑这个包
//       pnpm test --list                        列出能跑的包
//       VITEST_MAX_WORKERS=2 pnpm test router   改 worker 数（缺省 3）
// 不写包名、写了几个包都直接拒绝，一个测试进程也不起
// 同时开几个 pnpm test、直接 vitest run 不带用例路径，与全量是同一回事，不要这样绕开
// 全部包都过一遍由 CI 负责：只有在 GitHub Actions 里才收 --all
import { spawnSync } from 'node:child_process'
import { existsSync, readdirSync } from 'node:fs'
import { dirname, join, resolve } from 'node:path'
import process from 'node:process'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..')
/** 本机单个包的 vitest worker 上限：留出足够的核给正在用这台机器的人 */
const LOCAL_WORKERS = '3'
// 认 GITHUB_ACTIONS 而不是 CI：本机为了关掉交互也常设 CI=true，不能因此放开全量
const onRunner = process.env.GITHUB_ACTIONS === 'true'

/** 某个目录下带 tests/ 的子目录，id 是「<前缀><目录名>」 */
function scan(dir, prefix) {
  return readdirSync(join(ROOT, dir), { withFileTypes: true })
    .filter(entry => entry.isDirectory() && existsSync(join(ROOT, dir, entry.name, 'tests')))
    .map(entry => ({ id: `${prefix}${entry.name}`, name: entry.name, dir: `${dir}/${entry.name}` }))
}

const targets = [
  ...scan('packages', 'packages/'),
  ...scan('src/modules', 'modules/'),
  ...scan('src', ''),
]

/** 说明为什么不跑、该怎么写，以退出码 2 结束 */
function refuse(reason) {
  console.error(`[test] ✗ ${reason}`)
  console.error('  测试必须分包跑，一次一个：pnpm test <包>，跑完一个再跑下一个；只验一处改动用 pnpm exec vitest run <用例路径>')
  console.error(`  可选的包：${targets.map(target => target.id).join(' ')}`)
  process.exit(2)
}

/** 直接用 node 起 vitest：不经 shell，参数里的空格与特殊字符原样送到 */
function vitest(args, env = process.env) {
  const result = spawnSync(process.execPath, [
    join(ROOT, 'node_modules/vitest/vitest.mjs'),
    ...args,
  ], { cwd: ROOT, stdio: 'inherit', env })
  return result.status ?? 1
}

const argv = process.argv.slice(2)
// -- 之前是本脚本的参数，之后的交给 vitest
const split = argv.indexOf('--')
const own = split === -1
  ? argv
  : argv.slice(0, split)
const passthrough = split === -1
  ? []
  : argv.slice(split + 1)
const watch = own.includes('--watch')

if (own.includes('--list')) {
  for (const { id, dir } of targets)
    console.log(`${id.padEnd(28)} ${dir}`)
  process.exit(0)
}

if (own.includes('--all')) {
  if (!onRunner)
    refuse('全量测试已禁用，--all 只有 CI 能用')
  process.exit(vitest(['run', ...passthrough]))
}

const flags = own.filter(arg => arg.startsWith('-') && arg !== '--watch')
const named = own.filter(arg => !arg.startsWith('-'))
if (flags.length > 0)
  refuse(`不收这些参数：${flags.join(' ')}（交给 vitest 的参数写在 -- 之后）`)
if (named.length === 0)
  refuse('没写跑哪个包，全量测试已禁用')
if (named.length > 1)
  refuse(`一次只能跑一个包，收到 ${named.length} 个：${named.join(' ')}`)

// 写全的（packages/files、modules/files、src/modules/files）只对上一个；只写名字的可能两边都有
const wanted = named[0].replaceAll('\\', '/').replace(/\/+$/, '')
const exact = targets.filter(target => target.id === wanted || target.dir === wanted)
const matched = exact.length > 0
  ? exact
  : targets.filter(target => target.name === wanted)
if (matched.length === 0)
  refuse(`没有这个包：${named[0]}`)
if (matched.length > 1)
  refuse(`${named[0]} 有几个，写全一点：${matched.map(target => target.id).join(' 或 ')}`)

const [target] = matched
const workers = process.env.VITEST_MAX_WORKERS ?? LOCAL_WORKERS
console.log(`[test] 只跑 ${target.dir}，vitest worker 上限 ${workers}`)
process.exit(vitest([
  watch ? 'watch' : 'run',
  `${target.dir}/tests/`,
  ...passthrough,
], { ...process.env, VITEST_MAX_WORKERS: workers }))
