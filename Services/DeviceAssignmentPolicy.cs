using System;

namespace QC_Management.Services
{
    public static class DeviceAssignmentPolicy
    {
        public static bool MatchesGroup(int? categoryId,int? selectedCategoryId,bool allGroups)
            =>allGroups||categoryId==selectedCategoryId;

        public static bool MatchesStatus(bool assigned,string? status)
            =>status switch { "Đã gán"=>assigned,"Chưa gán"=>!assigned,_=>true };

        public static string NormalizeMethod(string? method)=>(method??"").Trim();

        public static bool MethodChanged(string? before,string? after)
            =>!string.Equals(NormalizeMethod(before),NormalizeMethod(after),StringComparison.Ordinal);
    }
}
