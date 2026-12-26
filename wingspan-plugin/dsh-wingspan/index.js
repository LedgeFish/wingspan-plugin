import { connect } from 'node:net'
import { execFile } from 'node:child_process'
import { defineToolCompat } from './define-tool.js'

export const name = 'dsh-wingspan'
export const inject = ['tools', 'mcpManager']

const PORT = 18081
const SERVER = 'wingspan'
const APP_ID = '1054490'
const GAME_DIR = 'E:\\Steam\\steamapps\\common\\Wingspan'

function portOpen(port = PORT, timeout = 800) {
  return new Promise(function (resolve) {
    const s = connect({ host: '127.0.0.1', port })
    const done = function (v) { try { s.destroy() } catch (e) {} resolve(v) }
    s.setTimeout(timeout)
    s.once('connect', function () { done(true) })
    s.once('timeout', function () { done(false) })
    s.once('error', function () { done(false) })
  })
}

function sleep(ms) { return new Promise(function (r) { setTimeout(r, ms) }) }

async function start(ctx) {
  if (await portOpen()) return await reconnect(ctx, '游戏已在运行')
  // 走 Steam 启动（Doorstop 只有在 Steam 拉起时才会注入）
  await new Promise(function (resolve) {
    execFile('powershell.exe', ['-NoProfile', '-Command', 'Start-Process "steam://rungameid/' + APP_ID + '"'], { windowsHide: true }, function () { resolve() })
  })
  let up = false
  for (let i = 0; i < 90; i++) {
    await sleep(2000)
    if (await portOpen()) { up = true; break }
  }
  if (!up) return { ok: false, message: '游戏已启动，但 18081 在 180 秒内没就绪。检查：1) 游戏目录里 winhttp.dll/Doorstop.dll 是否装好；2) doorstop_config.ini 里 enabled=true；3) 游戏是否停在标题画面太久' }
  return await reconnect(ctx, '游戏已启动')
}

async function reconnect(ctx, prefix) {
  try {
    if (ctx && ctx.mcpManager && typeof ctx.mcpManager.restart === 'function') {
      await ctx.mcpManager.restart(SERVER)
      await sleep(1500)
    }
  } catch (e) {
    return { ok: true, message: prefix + '，但 MCP 重连失败：' + String((e && e.message) || e) }
  }
  return { ok: true, message: prefix + '，MCP 已重连（127.0.0.1:18081）' }
}

async function stop() {
  return await new Promise(function (resolve) {
    execFile('powershell.exe', ['-NoProfile', '-Command', "Get-Process Wingspan -ErrorAction SilentlyContinue | Stop-Process -Force"], { windowsHide: true }, function (err) {
      if (err) resolve({ ok: false, message: String(err.message || err) })
      else resolve({ ok: true, message: '已关闭 Wingspan' })
    })
  })
}

export function apply(ctx) {
  ctx.tools.register(defineToolCompat({
    name: 'wingspan_launch',
    description: '启动或关闭展翅翱翔（Wingspan）AI 实例，并在启动后重启它的 MCP 连接（127.0.0.1:18081）。action=start/status/stop。',
    parameters: {
      action: { type: 'string', description: 'start（启动并重连）/ status（查看是否在线）/ stop（关闭游戏）' },
    },
    output: {
      schema: {
        type: 'object',
        additionalProperties: false,
        properties: {
          ok: { type: 'boolean', required: true },
          message: { type: 'string', required: true },
        },
      },
      render(args, value) {
        return [{ type: 'text', text: String((value && value.message) || '') }]
      },
    },
    async execute(args) {
      const action = String((args && args.action) || 'status')
      if (action === 'start') return start(ctx)
      if (action === 'stop') return stop()
      const up = await portOpen()
      return { ok: true, message: up ? '展翅翱翔在线（18081）' : '展翅翱翔未运行（或 MCP 未就绪）' }
    },
  }))
}
