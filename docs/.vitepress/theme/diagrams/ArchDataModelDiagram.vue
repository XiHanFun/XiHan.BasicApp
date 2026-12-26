<script setup lang="ts">
import DiagramFrame from "../diagram-kit/DiagramFrame.vue";

interface Box {
  x: number;
  y: number;
  w: number;
  name: string;
  lines: string[];
  cls: string;
  mono: boolean;
}

const col = [28, 192, 356, 520];
const row = [56, 156, 256, 356];
const tx = 711;

const boxes: Box[] = [
  { x: col[0], y: row[0], w: 148, name: "SysEdition", lines: ["价格、计费周期", "用户与存储配额"], cls: "n", mono: true },
  { x: col[1], y: row[0], w: 148, name: "SysTenant", lines: ["TenantId（目录键）", "EditionId · 隔离方式"], cls: "n", mono: true },
  { x: col[2], y: row[0], w: 148, name: "租户目录（框架）", lines: ["tenant_record", "独立库连接串为密文"], cls: "n-gray", mono: false },
  { x: col[0], y: row[1], w: 148, name: "SysEditionGrant", lines: ["EditionId", "PermissionCode"], cls: "n", mono: true },
  { x: col[1], y: row[1], w: 148, name: "SysTenantMember", lines: ["TenantId · UserId", "生效与到期"], cls: "n", mono: true },
  { x: col[2], y: row[1], w: 148, name: "SysUser", lines: ["HomeTenantId", "ExternalPartyId"], cls: "n-brand", mono: true },
  { x: col[3], y: row[1], w: 148, name: "SysUserSecurity", lines: ["UserId（一对一）", "密码散列、双因素"], cls: "n", mono: true },
  { x: col[0], y: row[2], w: 148, name: "SysRole", lines: ["OwnerTenantId · Code", "数据范围"], cls: "n", mono: true },
  { x: col[1], y: row[2], w: 148, name: "SysUserRole", lines: ["UserId · RoleId", "生效与到期"], cls: "n", mono: true },
  { x: col[2], y: row[2], w: 148, name: "SysUserSession", lines: ["UserId", "ActiveTenantId"], cls: "n", mono: true },
  { x: col[3], y: row[2], w: 148, name: "SysSessionRole", lines: ["SessionId · RoleId", "会话激活的角色"], cls: "n", mono: true },
  { x: col[0], y: row[3], w: 148, name: "SysRoleInheritance", lines: ["RoleId · ParentId", "只存直接边"], cls: "n", mono: true },
  { x: col[1], y: row[3], w: 148, name: "权限授予（框架）", lines: ["permission_grant_record", "SubjectId · Permission"], cls: "n-gray", mono: false },
  { x: col[2], y: row[3], w: 148, name: "SysMenu", lines: ["ParentId（自引用）", "两侧共用一棵树"], cls: "n", mono: true },
  { x: tx, y: row[0], w: 164, name: "SysDepartment", lines: ["ParentId · LeaderUserId", "部门树"], cls: "n", mono: true },
  { x: tx, y: row[1], w: 164, name: "SysDepartmentHierarchy", lines: ["AncestorId · DescendantId", "闭包表：全部祖先与后代"], cls: "n", mono: true },
  { x: tx, y: row[2], w: 164, name: "SysUserDepartment", lines: ["UserId · DepartmentId", "PositionId · 聚合根"], cls: "n-green", mono: true },
  { x: tx, y: row[3], w: 164, name: "SysPosition", lines: ["Code", "岗位"], cls: "n", mono: true },
];

const links = [
  "M102 156 V116",
  "M192 85 H178",
  "M266 156 V116",
  "M340 185 H354",
  "M470 156 V136 H300 V116",
  "M520 185 H506",
  "M430 256 V216",
  "M520 285 H506",
  "M192 280 H178",
  "M340 300 H348 V200 H354",
  "M102 356 V316",
  "M192 385 H184 V300 H178",
  "M793 156 V116",
  "M875 285 H882 V85 H877",
  "M793 314 V354",
];
</script>

<template>
  <DiagramFrame caption="核心实体的关系：箭头从持有 ID 列的一方指向被引用的一方。左边是平台库：租户、套餐、账号、会话、角色与授权，角色一系按 OwnerTenantId 分平台与租户两侧，普通授予写在框架的权限授予记录里；右边是租户库：部门、部门层级、岗位与部门成员，部门成员经 UserId 跨库引用平台库的账号" :width="900" :min-width="720">
    <svg viewBox="0 0 900 470" role="img" aria-label="核心实体关系图">
      <defs>
        <marker id="adm-a" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah" d="M0 0L10 5L0 10z" />
        </marker>
        <marker id="adm-aw" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
          <path class="ah-warn" d="M0 0L10 5L0 10z" />
        </marker>
      </defs>

      <text class="t2 bold" x="12" y="26">平台库（default 连接）</text>
      <text class="t2 bold" x="698" y="26">租户库（独立库时在 shard）</text>
      <rect class="zone" x="12" y="36" width="670" height="392" rx="8" />
      <rect class="zone" x="698" y="36" width="190" height="392" rx="8" />

      <g v-for="box in boxes" :key="box.name">
        <rect :class="box.cls" :x="box.x" :y="box.y" :width="box.w" height="58" rx="6" />
        <text :class="box.mono ? 't bold mono c' : 't bold c'" :x="box.x + box.w / 2" :y="box.y + 20">{{ box.name }}</text>
        <text v-for="(line, i) in box.lines" :key="line" class="t3 c" :x="box.x + box.w / 2" :y="box.y + 37 + i * 14">{{ line }}</text>
      </g>

      <path v-for="d in links" :key="d" class="l" :d="d" fill="none" marker-end="url(#adm-a)" />
      <line class="l dash" x1="340" y1="85" x2="354" y2="85" marker-end="url(#adm-a)" />

      <path class="l-warn dash" d="M711 300 H690 V236 H470 V216" fill="none" marker-end="url(#adm-aw)" />
      <text class="t3 tw c" x="590" y="250">UserId（跨库引用）</text>

      <text class="t3" x="12" y="452">实线箭头只是 ID 列的引用，库里不建外键；SysTenant 到租户目录的虚线是同一工作单元里的同步；灰框是框架的记录</text>
    </svg>
  </DiagramFrame>
</template>
