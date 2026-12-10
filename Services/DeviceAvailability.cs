using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QC_Management.Models;

namespace QC_Management.Services
{
    public static class DeviceAvailability
    {
        // Status is current operational status, not a reconstruction of historical status.
        public static async Task EnsureActiveAsync(IEnumerable<int> deviceIds)
        {
            var ids = deviceIds.Distinct().ToList();
            if (ids.Count == 0) return;
            using var db = new QcManagmentContext();
            var devices = await db.Devices.AsNoTracking().Where(d => ids.Contains(d.Id)).ToListAsync();
            var blocked = devices.Where(d => d.DeviceStatus != Device.Active)
                .Select(d => $"{d.Name}: {d.StatusLabel}").ToList();
            blocked.AddRange(ids.Where(id => devices.All(d => d.Id != id)).Select(id => $"Không tìm thấy thiết bị ID {id}"));
            if (blocked.Count > 0)
                throw new InvalidOperationException("Không thể nhập/chuyển kết quả cho thiết bị không hoạt động:\n" + string.Join("\n", blocked) + "\nDữ liệu đang chờ vẫn được giữ nguyên.");
        }
    }
}
