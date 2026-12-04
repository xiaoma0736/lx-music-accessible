#!/usr/bin/env node
'use strict'

// 汽水 App 端签名桥：把 bdms.node 的 generateHttpSignatureHeaders 暴露成
// stdin JSON -> stdout JSON，供 C# 主程序按需调用。
// 输入：
//   { "bdmsPath": "...bdms.node", "deviceId": "16位数字",
//     "url": "https://api.qishui.com/...", "body": "...",
//     "headers": { "User-Agent": "...", "Cookie": "..." } }
// 输出：
//   { "headers": { "X-Helios": "...", "X-Medusa": "..." } }
// bdms.node 需要同目录的 metasecml.dll；找不到时退出码非 0。

const fs = require('fs')

function readStdin() {
  try {
    return fs.readFileSync(0, 'utf8')
  } catch {
    return ''
  }
}

function fail(message) {
  process.stderr.write(String(message || 'signer failed'))
  process.exit(1)
}

try {
  const request = JSON.parse(readStdin() || '{}')
  if (!request.bdmsPath) fail('缺少 bdmsPath')
  if (!request.deviceId) fail('缺少 deviceId')
  if (!request.url) fail('缺少 url')

  const bdms = require(request.bdmsPath)
  bdms.init({ deviceId: String(request.deviceId) })

  const headers = request.headers && typeof request.headers === 'object' ? request.headers : {}
  const headerLines = Object.entries(headers)
    .filter(([name, value]) => name && value !== undefined && value !== null)
    .flatMap(([name, value]) => [`${name}\r\n${value}`])
    .join('\r\n')

  const raw = bdms.generateHttpSignatureHeaders(String(request.url), headerLines) || ''
  const fields = String(raw).split('\r\n').filter(item => item.trim())
  const signed = {}
  for (let index = 0; index + 1 < fields.length; index += 2) {
    signed[fields[index]] = fields[index + 1]
  }
  if (!signed['X-Helios'] || !signed['X-Medusa']) {
    fail(`签名不完整，收到 ${Object.keys(signed).length} 个字段`)
  }

  process.stdout.write(JSON.stringify({ headers: signed }))
} catch (error) {
  fail(error && error.message ? error.message : error)
}
