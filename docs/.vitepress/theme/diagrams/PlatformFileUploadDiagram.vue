<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="大文件上传：先按内容摘要试秒传；没命中再发起分片上传，分片经签名地址直连存储，中断后按存储里已有的分片续传，最后由后端按存储里的分片完成并回读校验" :width="900" :min-width="720">
    <svg viewBox="0 0 900 476" role="img" aria-label="秒传、分片直传与续传的时序">
      <defs>
        <marker id="pfu-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pfu-ab" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-brand" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="pfu-ag" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-green" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 参与方 -->
      <rect class="n-soft" x="40" y="16" width="140" height="44" rx="8" />
      <text class="t bold c" x="110" y="36">浏览器</text>
      <text class="t3 c mono" x="110" y="52">~/files uploadFile</text>

      <rect class="n-brand" x="370" y="16" width="160" height="44" rx="8" />
      <text class="t bold c" x="450" y="36">后端 Files</text>
      <text class="t3 c" x="450" y="52">操作与上传记录</text>

      <rect class="n" x="710" y="16" width="160" height="44" rx="8" />
      <text class="t bold c" x="790" y="36">对象存储</text>
      <text class="t3 c" x="790" y="52">S3 兼容服务或 /blobs</text>

      <!-- 生命线 -->
      <line class="l dash" x1="110" y1="60" x2="110" y2="440" />
      <line class="l dash" x1="450" y1="60" x2="450" y2="440" />
      <line class="l dash" x1="790" y1="60" x2="790" y2="440" />

      <!-- 秒传 -->
      <text class="t2 c" x="280" y="86">files.fast-upload（SHA-256）</text>
      <line class="l" x1="110" y1="94" x2="448" y2="94" marker-end="url(#pfu-a)" />
      <text class="t3 c" x="280" y="112">同一侧有相同内容即直接得到文件</text>
      <line class="l dash" x1="450" y1="118" x2="112" y2="118" marker-end="url(#pfu-a)" />

      <!-- 发起 -->
      <text class="t2 c" x="280" y="148">files.start-upload</text>
      <line class="l" x1="110" y1="156" x2="448" y2="156" marker-end="url(#pfu-a)" />
      <text class="t2 c" x="620" y="148">发起分片上传</text>
      <line class="l" x1="450" y1="156" x2="788" y2="156" marker-end="url(#pfu-a)" />
      <text class="t3 c" x="280" y="174">uploadId 与分片大小</text>
      <line class="l dash" x1="450" y1="180" x2="112" y2="180" marker-end="url(#pfu-a)" />

      <!-- 签名 -->
      <text class="t2 c" x="280" y="210">files.sign-upload-parts（每批至多 100 片）</text>
      <line class="l" x1="110" y1="218" x2="448" y2="218" marker-end="url(#pfu-a)" />
      <text class="t3 c" x="280" y="236">各片的签名地址，LinkLifetime 内有效</text>
      <line class="l dash" x1="450" y1="242" x2="112" y2="242" marker-end="url(#pfu-a)" />

      <!-- 直传 -->
      <text class="t2 c" x="620" y="272">逐片 PUT，3 片并发，不经过后端</text>
      <line class="l-brand thick" x1="110" y1="280" x2="788" y2="280" marker-end="url(#pfu-ab)" />

      <!-- 续传 -->
      <text class="t2 c" x="280" y="310">中断后 files.upload-session</text>
      <line class="l" x1="110" y1="318" x2="448" y2="318" marker-end="url(#pfu-a)" />
      <text class="t2 c" x="620" y="310">列出已上传的分片</text>
      <line class="l" x1="450" y1="318" x2="788" y2="318" marker-end="url(#pfu-a)" />
      <text class="t3 c" x="280" y="336">已传的编号，浏览器只补缺的</text>
      <line class="l dash" x1="450" y1="342" x2="112" y2="342" marker-end="url(#pfu-a)" />

      <!-- 完成 -->
      <text class="t2 c" x="280" y="372">files.complete-upload</text>
      <line class="l" x1="110" y1="380" x2="448" y2="380" marker-end="url(#pfu-a)" />
      <text class="t2 c" x="620" y="372">按已上传的分片完成，回读算 SHA-256</text>
      <line class="l" x1="450" y1="380" x2="788" y2="380" marker-end="url(#pfu-a)" />

      <rect class="n-green" x="370" y="394" width="160" height="40" rx="6" />
      <text class="t2 c" x="450" y="411">写文件与主副本</text>
      <text class="t3 c" x="450" y="426">计入租户存储配额</text>
      <line class="l-green" x1="370" y1="414" x2="112" y2="414" marker-end="url(#pfu-ag)" />
      <text class="t3 c" x="240" y="406">文件</text>

      <text class="t3" x="40" y="464">16 MiB 以内一次请求传完（POST /api/files/upload），不走分片；本地存储时「对象存储」一栏是宿主的 /blobs 签名端点</text>
    </svg>
  </DiagramFrame>
</template>
