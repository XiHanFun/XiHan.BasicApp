<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";
</script>

<template>
  <DiagramFrame caption="部门树只存直接上级，祖先与后代的关系另存在闭包表里；人与部门、岗位的关系是一张归属表，一个人可以在几个部门各任一个岗位，其中恰有一个主部门" :width="760" :min-width="680">
    <svg viewBox="0 0 760 350" role="img" aria-label="部门树、闭包表与部门成员">
      <defs>
        <marker id="aos-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <!-- 部门树 -->
      <rect class="zone" x="12" y="12" width="232" height="290" rx="10" />
      <text class="t2 bold" x="26" y="34">部门树</text>
      <text class="t3 mono" x="26" y="52">sys_department</text>
      <text class="t3" x="26" y="68">每个部门只记直接上级</text>

      <rect class="n-brand" x="78" y="86" width="104" height="36" rx="6" />
      <text class="t bold c m" x="130" y="104">总部 hq</text>
      <line class="l" x1="110" y1="122" x2="80" y2="158" marker-end="url(#aos-a)" />
      <line class="l" x1="150" y1="122" x2="184" y2="158" marker-end="url(#aos-a)" />

      <rect class="n" x="26" y="160" width="104" height="36" rx="6" />
      <text class="t c m" x="78" y="178">研发中心 rd</text>
      <rect class="n" x="140" y="160" width="92" height="36" rx="6" />
      <text class="t c m" x="186" y="178">市场部 mkt</text>
      <line class="l" x1="78" y1="196" x2="78" y2="232" marker-end="url(#aos-a)" />

      <rect class="n" x="26" y="234" width="104" height="36" rx="6" />
      <text class="t c m" x="78" y="252">平台组 platform</text>
      <text class="t3" x="140" y="256">（示例）</text>

      <!-- 闭包表 -->
      <rect class="zone" x="258" y="12" width="232" height="290" rx="10" />
      <text class="t2 bold" x="272" y="34">闭包表</text>
      <text class="t3 mono" x="272" y="52">sys_department_hierarchy</text>
      <text class="t3" x="272" y="68">每对「祖先—后代」一行，含自身</text>

      <text class="t3 bold" x="272" y="96">祖先</text>
      <text class="t3 bold" x="352" y="96">后代</text>
      <text class="t3 bold" x="440" y="96">深度</text>
      <line class="l dash" x1="272" y1="104" x2="476" y2="104" />

      <rect class="n-soft" x="266" y="112" width="216" height="24" rx="4" />
      <text class="t mono" x="272" y="128">rd</text>
      <text class="t mono" x="352" y="128">rd</text>
      <text class="t mono" x="446" y="128">0</text>
      <rect class="n-soft" x="266" y="140" width="216" height="24" rx="4" />
      <text class="t mono" x="272" y="156">rd</text>
      <text class="t mono" x="352" y="156">platform</text>
      <text class="t mono" x="446" y="156">1</text>
      <text class="t mono" x="272" y="184">hq</text>
      <text class="t mono" x="352" y="184">platform</text>
      <text class="t mono" x="446" y="184">2</text>
      <text class="t mono" x="272" y="208">platform</text>
      <text class="t mono" x="352" y="208">platform</text>
      <text class="t mono" x="446" y="208">0</text>
      <text class="t3" x="272" y="230">…… 其余部门同理</text>

      <text class="t2 tg" x="272" y="262">查「rd 及下级」= 祖先是 rd 的行</text>
      <text class="t3" x="272" y="282">一次索引查询，不逐层递归</text>

      <!-- 部门成员 -->
      <rect class="zone" x="504" y="12" width="244" height="290" rx="10" />
      <text class="t2 bold" x="518" y="34">部门成员</text>
      <text class="t3 mono" x="518" y="52">sys_user_department</text>
      <text class="t3" x="518" y="68">用户 × 部门，同一部门只一条</text>

      <rect class="n-green" x="518" y="86" width="216" height="52" rx="6" />
      <text class="t bold" x="530" y="106">张三 · 研发中心 · 经理</text>
      <text class="t3" x="530" y="126">主部门；工号、职级、入职时间</text>
      <rect class="n" x="518" y="146" width="216" height="40" rx="6" />
      <text class="t" x="530" y="170">张三 · 平台组 · 工程师</text>
      <rect class="n-green" x="518" y="194" width="216" height="40" rx="6" />
      <text class="t" x="530" y="218">李四 · 市场部 · 专员（主部门）</text>

      <text class="t3" x="518" y="262">岗位（sys_position）是租户内的字典，</text>
      <text class="t3" x="518" y="280">在归属上引用，不挂在部门树上</text>

      <!-- 使用方 -->
      <text class="t2" x="12" y="330">数据范围、字段安全的部门规则、按部门投递通知、流程按部门与岗位找受理人，都从这三张表读。</text>
    </svg>
  </DiagramFrame>
</template>
