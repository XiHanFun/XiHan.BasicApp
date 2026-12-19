// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Operations.MyTrustedDevices;

/// <summary>
/// <c>my-trusted-devices.list</c> 的请求
/// </summary>
public sealed record MyTrustedDevicesRequest;

/// <summary>
/// 本人信任的一台设备
/// </summary>
/// <param name="Id">设备 ID</param>
/// <param name="Device">设备类型：Desktop、Mobile、Tablet、Bot</param>
/// <param name="Browser">浏览器</param>
/// <param name="Os">操作系统</param>
/// <param name="IpAddress">最近一次登录的 IP</param>
/// <param name="Location">最近一次登录的地点</param>
/// <param name="TrustedAt">开始信任的时间</param>
/// <param name="TrustedUntil">信任到期时间（按系统参数现在的天数算，调短了即提前）</param>
/// <param name="LastSeenAt">最近一次登录时间</param>
/// <param name="IsCurrent">是不是正在用的这台设备</param>
public sealed record MyTrustedDeviceResponse(Guid Id, string? Device, string? Browser, string? Os, string? IpAddress, string? Location, DateTimeOffset TrustedAt, DateTimeOffset TrustedUntil, DateTimeOffset LastSeenAt, bool IsCurrent)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="device">信任中的设备</param>
    /// <param name="days">系统参数里记住设备的天数</param>
    /// <param name="currentHash">本次请求的设备 Cookie 散列</param>
    /// <returns>给本人看的可信设备</returns>
    public static MyTrustedDeviceResponse From(SysUserDevice device, int days, string? currentHash)
    {
        ArgumentNullException.ThrowIfNull(device);
        // 到期取记下的与按现在的天数算的两者里早的：系统参数调短后，先前的信任随之提前到期
        var trustedAt = device.TrustedAt!.Value;
        var byDays = trustedAt.AddDays(days);
        var until = device.TrustedUntil is { } stored && stored < byDays ? stored : byDays;
        return new MyTrustedDeviceResponse(device.Id, device.Device, device.Browser, device.Os, device.IpAddress, device.Location, trustedAt, until, device.LastSeenAt, string.Equals(device.TokenHash, currentHash, StringComparison.Ordinal));
    }
}

/// <summary>
/// 本人信任的全部设备
/// </summary>
/// <param name="Items">设备，最近开始信任的在前</param>
/// <param name="RememberDeviceDays">系统参数里记住设备的天数；0 即不提供记住设备</param>
public sealed record MyTrustedDevicesResponse(IReadOnlyList<MyTrustedDeviceResponse> Items, int RememberDeviceDays);

/// <summary>
/// <c>my-trusted-devices.delete</c> 的请求
/// </summary>
/// <param name="Ids">设备 ID</param>
public sealed record MyTrustedDeviceIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);
