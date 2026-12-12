using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gurobi;
using OptimizationIntegrationSystem.zhenghao;
using OptimizationIntegrationSystem.zhenghao.ClassName;

namespace OptimizationIntegrationSystem.zhenghao
{
    class DynConstrGenerater
    {
        List<IndividualType> individualTypeList;
        List<IndividualType> individualTypeListPas;
        List<ArcType> arcTypesList;
        IndividualType pasUp;
        IndividualType pasDown;
        IndividualType veh;IndividualType visveh;
        ArcType typeTravel;
        ArcType typeDwell;
        ArcType typeStart;
        ArcType typeEnd;
        ArcType typeOper;
        ArcType typeTsOpDown;
        ArcType typeTsOpUp;
        Point pointO;
        Point pointD;
        Point pointVO;
        Point pointVD;
        Point pointTsO;
        Point pointTsD;
        GRBModel myModel_sta;
        GRBModel myModel_dy;
        int ImT;
        Dictionary<IndividualType, List<IndexGRBVar>> VarZDic;
        Dictionary<IndividualType, List<IndexGRBVar>> VarZDic_dy;
        Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarYDic;
        Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarYDic_dy;
        int capacity;
        int pointNumPas;
        List<IndividualID> VehList;
        Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic;
        Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic_dy;
        Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, List<Arc>>>> arcDicIndiTypeIDArcType;
        Dictionary<IndividualType, Dictionary<IndividualID, List<Arc>>> arcDicIndiTypeID;
        public DynConstrGenerater(GRBModel myModel_sta, GRBModel myModel_dy, int ImT,
            Dictionary<IndividualType, List<IndexGRBVar>> VarZDic,
            Dictionary<IndividualType, List<IndexGRBVar>> VarZDic_dy,
            Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarYDic,
            Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarYDic_dy,
            Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic,
            Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic_dy,
          Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, List<Arc>>>> arcDicIndiTypeIDArcType,
          Dictionary<IndividualType, Dictionary<IndividualID, List<Arc>>> arcDicIndiTypeID, int pointNumPas)
        {
            this.arcDic = arcDic;
            this.arcDic_dy = arcDic_dy;
            this.arcDicIndiTypeIDArcType = arcDicIndiTypeIDArcType;
            this.arcDicIndiTypeID = arcDicIndiTypeID;
            this.pointNumPas = pointNumPas;
            this.VarYDic = VarYDic;
            this.VarYDic_dy= VarYDic_dy;
            this.VarZDic_dy = VarZDic_dy;
            this.VarZDic = VarZDic;
            this.ImT = ImT;
            this.myModel_sta = myModel_sta;
            this.myModel_dy = myModel_dy;
            individualTypeList = new List<IndividualType>();
            individualTypeListPas = new List<IndividualType>();
            individualTypeList = arcDic.Keys.ToList();

            pasUp = "pasUp";
            pasDown = "pasDown";
            veh = "veh";
            individualTypeListPas.Add(pasUp);
            individualTypeListPas.Add(pasDown);

            VehList = new List<IndividualID>();
            VehList = arcDic[veh].Keys.ToList();

            arcTypesList = new List<ArcType>();
            typeTravel = "travel";
            typeDwell = "dwell";
            typeStart = "start";
            typeEnd = "end";
            typeOper = "oper";
            typeTsOpDown = "tsopdown";
            typeTsOpUp = "tsopup";
            arcTypesList.Add(typeTravel);
            arcTypesList.Add(typeDwell);
            arcTypesList.Add(typeStart);
            arcTypesList.Add(typeEnd);
            arcTypesList.Add(typeOper);
            arcTypesList.Add(typeTsOpDown);
            arcTypesList.Add(typeTsOpUp);
            pointO.individualID = "O";pointO.individualID.O_or_D_or_M_none = "none"; pointO.individualID.OutOrBack = "none";
            pointO.pointType = "O";
            pointD.individualID = "D"; pointD.individualID.O_or_D_or_M_none = "none";pointD.individualID.OutOrBack = "none"; 
            pointD.pointType = "D";
            pointTsO.individualID = "TsO";pointTsO.individualID.O_or_D_or_M_none = "none";pointTsO.individualID.OutOrBack = "none";pointTsO.individualID.OutOrBack = "none";
            pointTsO.pointType = "TsO";
            pointTsD.individualID = "TsD";pointTsD.individualID.O_or_D_or_M_none = "none";pointTsD.individualID.OutOrBack = "none";
            pointTsD.pointType = "TsD";pointO.individualID.individualType = "none"; pointD.individualID.individualType = "none"; pointTsO.individualID.individualType = "none"; pointTsD.individualID.individualType = "none";
            pointVO.individualID = "VO"; pointVO.individualID.O_or_D_or_M_none = "none";pointVO.individualID.OutOrBack = "none";
            pointVO.pointType = "VO";
            pointVD.individualID = "VD"; pointVD.individualID.O_or_D_or_M_none = "none";pointVD.individualID.OutOrBack = "none";
            pointVD.pointType = "VD";
            pointVO.individualID.individualType = "none";
            pointVD.individualID.individualType = "none";
        }


        internal static bool IsCommittedInterval(int departure, int arrival, int implementationTime)
        {
            if (arrival < departure) throw new ArgumentException("An arc cannot arrive before departure.");
            return arrival <= implementationTime || departure < implementationTime;
        }

        internal static ArcGRBVar FindMatchingArc(IEnumerable<ArcGRBVar> candidates, Arc arc)
        {
            var matches = candidates.Where(candidate => candidate.arc.Equals(arc)).ToList();
            if (matches.Count > 1) throw new InvalidOperationException("Duplicate arc identity: " + arc.arcVarName);
            return matches.SingleOrDefault();
        }

        internal static bool IsBookkeepingArc(Arc arc)
        {
            if (arc.SpaceTimeVertex1.timeVertex != arc.SpaceTimeVertex2.timeVertex ||
                (arc.arcType.ToString() != "start" && arc.arcType.ToString() != "end")) return false;
            string tail = arc.SpaceTimeVertex1.spaceVertex.individualID.ToString();
            string head = arc.SpaceTimeVertex2.spaceVertex.individualID.ToString();
            return tail == "O" || tail == "VO" || tail == "TsO" ||
                head == "D" || head == "VD" || head == "TsD";
        }

        internal static bool IsUnusedVehicleEnd(Arc arc)
        {
            IndividualID origin = arc.SpaceTimeVertex1.spaceVertex.individualID;
            return arc.individualType == "veh" && arc.arcType.ToString() == "end" && arc.value == 0 &&
                arc.SpaceTimeVertex1.timeVertex == arc.SpaceTimeVertex2.timeVertex &&
                origin.OutOrBack == "Out" && origin.IDIndex == arc.individualID.IDIndex &&
                origin.individualType == arc.individualID.individualType && origin.UpOrDown == arc.individualID.UpOrDown &&
                arc.SpaceTimeVertex2.spaceVertex.individualID == "VD";
        }

        internal static bool MustFreezeArc(Arc arc, int implementationTime, bool hasPhysicalPrefix)
        {
            if (IsUnusedVehicleEnd(arc)) return false;
            if (IsBookkeepingArc(arc) && !hasPhysicalPrefix) return false;
            return IsCommittedInterval(arc.SpaceTimeVertex1.timeVertex, arc.SpaceTimeVertex2.timeVertex, implementationTime);
        }

        public GRBModel Generating_Dy_Constr()
        {
            Program.RequireIncumbent(myModel_sta, "Dynamic commitment freezing");
            if (myModel_dy == null) throw new ArgumentNullException("myModel_dy");
            var fixedAssignments = new HashSet<string>();
            var ownersWithPhysicalPrefix = new Dictionary<IndividualType, HashSet<IndividualID>>();
            foreach (var ownerType in VarYDic)
            {
                ownersWithPhysicalPrefix.Add(ownerType.Key, new HashSet<IndividualID>());
                foreach (var owner in ownerType.Value)
                {
                    bool hasPhysicalPrefix = owner.Value.Any(value =>
                        !IsBookkeepingArc(value.arc) &&
                        IsCommittedInterval(value.arc.SpaceTimeVertex1.timeVertex, value.arc.SpaceTimeVertex2.timeVertex, ImT) &&
                        Program.BinaryServiceValue(value.GRBV.X, value.GRBV.VarName) == 1);
                    if (hasPhysicalPrefix) ownersWithPhysicalPrefix[ownerType.Key].Add(owner.Key);
                    Dictionary<IndividualID, List<ArcGRBVar>> newOwners;
                    List<ArcGRBVar> newArcs;
                    if (!VarYDic_dy.TryGetValue(ownerType.Key, out newOwners) ||
                        !newOwners.TryGetValue(owner.Key, out newArcs))
                        throw new InvalidOperationException("Dynamic network removed owner " + owner.Key + ".");
                    foreach (ArcGRBVar oldArc in owner.Value)
                    {
                        if (!MustFreezeArc(oldArc.arc, ImT, hasPhysicalPrefix)) continue;
                        int oldValue = Program.BinaryServiceValue(oldArc.GRBV.X, oldArc.GRBV.VarName);
                        ArcGRBVar newArc = FindMatchingArc(newArcs, oldArc.arc);
                        if (newArc == null)
                        {
                            if (oldValue == 1)
                                throw new InvalidOperationException("Dynamic network removed committed arc " + oldArc.GRBV.VarName + ".");
                            continue;
                        }
                        myModel_dy.AddConstr(newArc.GRBV, GRB.EQUAL, oldValue, "Constr_add_" + oldArc.GRBV.VarName);

                        bool pickup = oldArc.arc.individualType == pasUp &&
                            oldArc.arc.SpaceTimeVertex1.spaceVertex.individualID.ToString() == "O" + oldArc.arc.individualID &&
                            oldArc.arc.SpaceTimeVertex2.spaceVertex.individualID == oldArc.arc.individualID;
                        bool delivery = oldArc.arc.individualType == pasDown &&
                            oldArc.arc.SpaceTimeVertex1.spaceVertex.individualID == oldArc.arc.individualID &&
                            oldArc.arc.SpaceTimeVertex2.spaceVertex.individualID.ToString() == "D" + oldArc.arc.individualID;
                        if (oldValue != 1 || !(pickup || delivery)) continue;
                        foreach (IndexGRBVar oldAssignment in VarZDic[veh].Where(value => value.IndividualIDPas == oldArc.arc.individualID))
                        {
                            string key = oldAssignment.IndividualIDPas + ":" + oldAssignment.IndividualIDVeh;
                            if (!fixedAssignments.Add(key)) continue;
                            IndexGRBVar newAssignment = VarZDic_dy[veh].SingleOrDefault(value =>
                                value.IndividualIDPas == oldAssignment.IndividualIDPas &&
                                value.IndividualIDVeh == oldAssignment.IndividualIDVeh);
                            if (newAssignment == null)
                                throw new InvalidOperationException("Dynamic network removed committed assignment " + key + ".");
                            myModel_dy.AddConstr(newAssignment.GRBV, GRB.EQUAL, oldAssignment.GRBV.X, "Constr_add_Z_" + key);
                        }
                    }
                }
            }

            // New arcs must not create departures or completed actions in the executed prefix.
            foreach (var ownerType in VarYDic_dy)
                foreach (var owner in ownerType.Value)
                {
                    Dictionary<IndividualID, List<ArcGRBVar>> oldOwners;
                    List<ArcGRBVar> oldArcs = null;
                    if (VarYDic.TryGetValue(ownerType.Key, out oldOwners)) oldOwners.TryGetValue(owner.Key, out oldArcs);
                    HashSet<IndividualID> prefixOwners;
                    bool hasPhysicalPrefix = ownersWithPhysicalPrefix.TryGetValue(ownerType.Key, out prefixOwners) && prefixOwners.Contains(owner.Key);
                    foreach (ArcGRBVar newArc in owner.Value)
                        if (MustFreezeArc(newArc.arc, ImT, hasPhysicalPrefix) &&
                            (oldArcs == null || FindMatchingArc(oldArcs, newArc.arc) == null))
                            myModel_dy.AddConstr(newArc.GRBV, GRB.EQUAL, 0, "Constr_no_past_" + newArc.GRBV.VarName);
                }

            foreach (IndividualType type in new IndividualType[] { pasUp, pasDown })
                foreach (IndividualID order in arcDic[type].Keys)
                {
                    double oldService = VarZDic[veh].Where(value => value.IndividualIDPas == order).Sum(value => value.GRBV.X);
                    if (Program.BinaryServiceValue(oldService, order.ToString()) == 0) continue;
                    var assignments = VarZDic_dy[veh].Where(value => value.IndividualIDPas == order).ToList();
                    if (assignments.Count == 0)
                        throw new InvalidOperationException("Dynamic network removed accepted order " + order + ".");
                    GRBLinExpr service = new GRBLinExpr();
                    foreach (IndexGRBVar assignment in assignments) service += assignment.GRBV;
                    myModel_dy.AddConstr(service, GRB.EQUAL, 1, "constr_Z_HaveToServe_" + order);
                }
            return myModel_dy;
        }
    }
}
