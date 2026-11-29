import type { KeyObject } from 'node:crypto'
import { Buffer } from 'node:buffer'
import { createHash, createPrivateKey, createPublicKey, generateKeyPairSync, sign } from 'node:crypto'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'

/** 示例插件旁挂清单里的发布者 */
export const PLUGIN_PUBLISHER = 'XiHanFun'

/** 签名文件在包里的路径，与后端 PluginSignature.Entry 一致 */
export const SIGNATURE_ENTRY = 'basicapp.signature.json'

/**
 * 端到端用的发布者私钥：放在系统临时目录、多次运行共用
 * 后端复用已经起着的实例时，它信任的仍是同一把公钥；并发创建时只有一个写入成功，其余读它
 */
function privateKey(): KeyObject {
  const file = path.join(os.tmpdir(), 'xihan-basicapp-e2e', 'plugin-signing.pem')
  if (!fs.existsSync(file)) {
    fs.mkdirSync(path.dirname(file), { recursive: true })
    const { privateKey: generated } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' })
    try {
      fs.writeFileSync(file, generated.export({ type: 'pkcs8', format: 'pem' }), { flag: 'wx' })
    }
    catch (error) {
      if ((error as NodeJS.ErrnoException).code !== 'EEXIST')
        throw error
    }
  }
  return createPrivateKey(fs.readFileSync(file, 'utf8'))
}

/** 受信任的公钥：SubjectPublicKeyInfo DER 的 Base64，与 BasicApp:Plugins:TrustedPublishers 的写法一致 */
export function trustedPublicKey(): string {
  return createPublicKey(privateKey()).export({ type: 'spki', format: 'der' }).toString('base64')
}

/**
 * 给插件包的条目签名：与后端 PluginSignature 同一算法
 * 内容清单是除签名文件外的每个条目一行「SHA-256、两个空格、路径」，按路径的序数排序；ECDSA P-256 + SHA-256，签名是 DER
 * @returns 签名文件的内容
 */
export function signatureOf(entries: ReadonlyArray<readonly [string, Buffer]>): Buffer {
  const key = privateKey()
  const lines = entries
    .filter(([name]) => name !== SIGNATURE_ENTRY && !name.endsWith('/'))
    .map(([name, data]) => [
      name,
      createHash('sha256').update(data).digest('hex'),
    ] as const)
    .sort(([a], [b]) => (a < b
      ? -1
      : a > b
        ? 1
        : 0))
    .map(([name, hash]) => `${hash}  ${name}\n`)
    .join('')
  const keyId = createHash('sha256').update(createPublicKey(key).export({ type: 'spki', format: 'der' })).digest('hex')
  const signature = sign('sha256', Buffer.from(lines, 'utf8'), { key, dsaEncoding: 'der' }).toString('base64')
  return Buffer.from(JSON.stringify({ algorithm: 'ecdsa-p256-sha256', key: keyId, signature }), 'utf8')
}
