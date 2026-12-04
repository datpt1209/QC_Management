using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using QC_Management.Models;

namespace QC_Management.Services;

public static class ExternalReportSnapshotService
{
    public static ExternalReportSnapshot Save(
        QcManagmentContext db,
        DataTable table,
        string reportType,
        string? programName,
        string? roundName,
        string? deviceName,
        string? createdBy)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(table);

        var rows = table.Rows.Cast<DataRow>()
            .Select(row => table.Columns.Cast<DataColumn>()
                .ToDictionary(
                    column => column.ColumnName,
                    column => row[column] == DBNull.Value ? string.Empty : Convert.ToString(row[column]) ?? string.Empty))
            .ToList();

        var snapshot = new ExternalReportSnapshot
        {
            ReportType = reportType,
            ProgramName = programName,
            RoundName = roundName,
            DeviceName = deviceName,
            CreatedAt = DateTime.Now,
            CreatedBy = createdBy,
            RowCount = table.Rows.Count,
            DataJson = JsonSerializer.Serialize(rows)
        };

        db.ExternalReportSnapshots.Add(snapshot);
        db.SaveChanges();
        return snapshot;
    }
}
