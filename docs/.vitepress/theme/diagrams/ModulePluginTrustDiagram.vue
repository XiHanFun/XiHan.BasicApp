<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="发布者用私钥对包的内容清单签名，平台登记发布者的公钥；包上传后只读核对、批准授予、安装为停用，启用后各节点在加载前按此刻的配置再判一次信任，再起插件进程" :width="780" :min-width="640">
    <svg viewBox="0 0 780 440" role="img" aria-label="插件的签名信任链与安装加载流程">
      <defs>
        <marker id="mpt-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mpt-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="mpt-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 发布者 -->
      <rect class="zone" x="16" y="16" width="230" height="408" rx="10" />
      <text class="t2" x="30" y="38">发布者</text>
      <rect class="n" x="28" y="56" width="100" height="56" rx="8" />
      <text class="t bold c" x="78" y="79">私钥 PEM</text>
      <text class="t3 c mono" x="78" y="98">keygen</text>
      <rect class="n" x="136" y="56" width="100" height="56" rx="8" />
      <text class="t bold c" x="186" y="79">插件包</text>
      <text class="t3 c" x="186" y="98">清单与产物</text>
      <rect class="n-brand" x="28" y="150" width="208" height="60" rx="8" />
      <text class="t bold c mono" x="132" y="174">plugins sign</text>
      <text class="t3 c" x="132" y="195">对内容清单签名</text>
      <rect class="n-soft" x="28" y="250" width="208" height="60" rx="8" />
      <text class="t bold c" x="132" y="274">已签名的包</text>
      <text class="t3 c mono" x="132" y="295">basicapp.signature.json</text>
      <rect class="n" x="28" y="340" width="208" height="56" rx="8" />
      <text class="t bold c" x="132" y="363">公钥与指纹</text>
      <text class="t3 c" x="132" y="382">keygen 打出，交给平台</text>
      <line class="l" x1="78" y1="112" x2="78" y2="148" marker-end="url(#mpt-a)" />
      <line class="l" x1="186" y1="112" x2="186" y2="148" marker-end="url(#mpt-a)" />
      <line class="l-brand" x1="132" y1="210" x2="132" y2="248" marker-end="url(#mpt-ab)" />
      <path class="l dash" d="M28 84 H22 V368 H26" marker-end="url(#mpt-a)" />

      <!-- 平台 -->
      <rect class="zone" x="262" y="16" width="502" height="408" rx="10" />
      <text class="t2" x="276" y="38">平台</text>
      <rect class="n" x="280" y="56" width="120" height="60" rx="8" />
      <text class="t bold c" x="340" y="80">上传包</text>
      <text class="t3 c" x="340" y="100">存进 Files</text>
      <rect class="n-brand" x="430" y="56" width="150" height="60" rx="8" />
      <text class="t bold c mono" x="505" y="80">plugins.inspect</text>
      <text class="t3 c" x="505" y="100">只读核对，出签名结论</text>
      <rect class="n-warn" x="610" y="56" width="140" height="60" rx="8" />
      <text class="t bold c" x="680" y="80">批准授予</text>
      <text class="t3 c" x="680" y="100">必须项一项不能少</text>

      <rect class="n" x="610" y="158" width="140" height="60" rx="8" />
      <text class="t bold c" x="680" y="182">安装</text>
      <text class="t3 c" x="680" y="202">登记版本，缺省停用</text>
      <rect class="n" x="430" y="158" width="150" height="60" rx="8" />
      <text class="t bold c" x="505" y="182">启用</text>
      <text class="t3 c" x="505" y="202">提交后对齐，再广播</text>
      <rect class="n" x="280" y="158" width="120" height="60" rx="8" />
      <text class="t bold c" x="340" y="182">各节点对齐</text>
      <text class="t3 c" x="340" y="202">按库里的启用加载</text>

      <rect class="n-warn" x="280" y="260" width="120" height="60" rx="8" />
      <text class="t bold c" x="340" y="284">信任复核</text>
      <text class="t3 c" x="340" y="304">按此刻的配置再判</text>
      <rect class="n" x="430" y="260" width="150" height="60" rx="8" />
      <text class="t bold c" x="505" y="284">解包</text>
      <text class="t3 c" x="505" y="304">按安装时的 SHA-256 核对</text>
      <rect class="n-green" x="610" y="260" width="140" height="60" rx="8" />
      <text class="t bold c" x="680" y="284">插件进程</text>
      <text class="t3 c" x="680" y="304">握手后接进宿主</text>

      <rect class="n-soft" x="280" y="350" width="200" height="50" rx="8" />
      <text class="t3 bold c mono" x="380" y="370">TrustedPublishers</text>
      <text class="t3 c" x="380" y="388">发布者名与公钥、AllowUnsigned</text>

      <line class="l" x1="400" y1="86" x2="428" y2="86" marker-end="url(#mpt-a)" />
      <line class="l" x1="580" y1="86" x2="608" y2="86" marker-end="url(#mpt-a)" />
      <line class="l" x1="680" y1="116" x2="680" y2="156" marker-end="url(#mpt-a)" />
      <line class="l" x1="610" y1="188" x2="582" y2="188" marker-end="url(#mpt-a)" />
      <line class="l" x1="430" y1="188" x2="402" y2="188" marker-end="url(#mpt-a)" />
      <line class="l" x1="340" y1="218" x2="340" y2="258" marker-end="url(#mpt-a)" />
      <line class="l" x1="400" y1="290" x2="428" y2="290" marker-end="url(#mpt-a)" />
      <line class="l-green" x1="580" y1="290" x2="608" y2="290" marker-end="url(#mpt-ag)" />
      <line class="l dash" x1="340" y1="350" x2="340" y2="322" marker-end="url(#mpt-a)" />

      <path class="l-brand" d="M236 280 H254 V86 H278" marker-end="url(#mpt-ab)" />
      <line class="l dash" x1="236" y1="372" x2="278" y2="372" marker-end="url(#mpt-a)" />
      <text class="t3" x="496" y="372">安装时与每次加载前都按它判</text>
      <text class="t3" x="496" y="390">撤掉公钥，已装的版本下次加载即失败</text>
    </svg>
  </DiagramFrame>
</template>
