<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="Program.cs 按参数分流：plugins 与 contracts export 各走一条短路，其余以命令名开头的进命令模式（不监听端口），没有命令名才正常启动" :min-width="640">
    <svg viewBox="0 0 800 400" role="img" aria-label="宿主按命令行参数分流的流程">
      <defs>
        <marker id="tcd-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="tcd-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 入口 -->
      <rect class="n" x="20" y="16" width="270" height="40" rx="8" />
      <text class="t mono c m" x="155" y="36">XiHan.BasicApp.Host 参数…</text>

      <!-- 判定一：plugins -->
      <rect class="n-soft" x="20" y="80" width="270" height="44" rx="8" />
      <text class="t c m" x="155" y="102">第一个参数是 plugins？</text>
      <rect class="n-gray" x="340" y="80" width="440" height="44" rx="8" />
      <text class="t bold mono" x="356" y="98">plugins keygen / plugins sign</text>
      <text class="t2" x="356" y="116">不构建宿主、不连库，只读写本机的密钥与插件包</text>

      <!-- 判定二：contracts export -->
      <rect class="n-soft" x="20" y="148" width="270" height="44" rx="8" />
      <text class="t c m" x="155" y="170">前两个参数是 contracts export？</text>
      <rect class="n-gray" x="340" y="148" width="440" height="44" rx="8" />
      <text class="t bold mono" x="356" y="166">contracts export --out &lt;目录&gt;</text>
      <text class="t2" x="356" y="184">构建宿主但不启动、不连库，写出三份契约文件</text>

      <!-- 判定三：命令名 -->
      <rect class="n-soft" x="20" y="216" width="270" height="52" rx="8" />
      <text class="t c" x="155" y="238">第一个参数不以 - 开头？</text>
      <text class="t3 c" x="155" y="256">（且不是 contracts）</text>

      <!-- 命令模式 -->
      <rect class="zone" x="340" y="216" width="440" height="168" rx="10" />
      <text class="t2" x="352" y="234">命令模式：同一套装配，HeadlessServer 不监听端口，日志写 stderr</text>

      <rect class="n-soft" x="356" y="244" width="184" height="44" rx="8" />
      <text class="t c m mono" x="448" y="266">schema upgrade | plan？</text>
      <rect class="n-warn" x="572" y="244" width="196" height="44" rx="8" />
      <text class="t bold c" x="670" y="262">不启动应用</text>
      <text class="t2 c" x="670" y="280">直接升级或预览表结构</text>

      <rect class="n-brand" x="356" y="312" width="412" height="60" rx="8" />
      <text class="t bold" x="372" y="334">启动应用（数据库、特性、内核）→ 分发命令 → 停止</text>
      <text class="t3 mono" x="372" y="356">help · graph · pipeline · operations · invoke · mcp · seed</text>

      <!-- 正常启动 -->
      <rect class="n-green" x="20" y="304" width="270" height="84" rx="8" />
      <text class="t bold c" x="155" y="326">正常启动（监听端口）</text>
      <text class="t2 c" x="155" y="348">AutoUpgrade 时先升级表结构</text>
      <text class="t2 c" x="155" y="370">→ 监听 9710 / 9711 → 按配置跑种子</text>

      <!-- 连线 -->
      <line class="l" x1="155" y1="56" x2="155" y2="78" marker-end="url(#tcd-a)" />

      <line class="l" x1="290" y1="102" x2="338" y2="102" marker-end="url(#tcd-a)" />
      <text class="t3 c" x="314" y="96">是</text>
      <line class="l" x1="155" y1="124" x2="155" y2="146" marker-end="url(#tcd-a)" />
      <text class="t3" x="162" y="140">否</text>

      <line class="l" x1="290" y1="170" x2="338" y2="170" marker-end="url(#tcd-a)" />
      <text class="t3 c" x="314" y="164">是</text>
      <line class="l" x1="155" y1="192" x2="155" y2="214" marker-end="url(#tcd-a)" />
      <text class="t3" x="162" y="208">否</text>

      <path class="l-brand" d="M290 242 H322 V266 H354" marker-end="url(#tcd-ab)" />
      <text class="t3 c" x="306" y="236">是</text>
      <line class="l" x1="540" y1="266" x2="570" y2="266" marker-end="url(#tcd-a)" />
      <text class="t3 c" x="555" y="260">是</text>
      <line class="l-brand" x1="448" y1="288" x2="448" y2="310" marker-end="url(#tcd-ab)" />
      <text class="t3" x="455" y="304">否</text>

      <line class="l" x1="155" y1="268" x2="155" y2="302" marker-end="url(#tcd-a)" />
      <text class="t3" x="162" y="290">否</text>
    </svg>
  </DiagramFrame>
</template>
