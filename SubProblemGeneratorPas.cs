using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using OptimizationIntegrationSystem.zhenghao;
using OptimizationIntegrationSystem.zhenghao.ClassName;
using Gurobi;

namespace OptimizationIntegrationSystem.zhenghao
{
    internal class SubProblemGeneratorPas
    {
        GRBModel myModel;
        Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertex>>> DicFirstSpaceTimeVertex;
        Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertex>>> DicSecondSpaceTimeVertex;
        Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertices>>> DicSpaceTimeVertices;
        List<SpaceTimeVertices> ListSpaceTimeVertices;
        Dictionary<IndividualType, Dictionary<IndividualID, List<Arc>>> arcDicIndiTypeID;
        Dictionary<SpaceTimeVertices, Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>>> arcGRBVarY_ID_ijtts;
        Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic;
        Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarDic_Type_ID_pas;
        Dictionary<IndividualID, List<ArcGRBVar>> VarDic_ID_veh;
        Dictionary<SpaceTimeVertices, Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>>> ArcGRBVarY_ID_ijtts;
        Dictionary<SpaceTimeVertices, Dictionary<IndividualType, List<ArcGRBVar>>> ArcGRBVarYListijtts;
        List<IndividualType> individualTypeList;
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
        int capacity = 4;
        List<IndividualType> pasTypeList;
        Dictionary<IndividualType, Dictionary<IndividualID, string>> Dic_typeID_str_A_theta;
        List<IndividualID> pasList;
        Dictionary<IndividualType, Dictionary<IndividualID, double>> u_dic_A_theta;
        Dictionary<MasterConstrType, Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<SpaceTimeVertices, Dictionary<RouteID, double>>>>> u_Oth_dic;
        Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, List<Arc>>>> arcDicIndiTypeIDArcType;
        int ID_sequence_pas;
        List<BB_info> pas_BB_info_subpro;
        List<BB_info> veh_BB_info_subpro;
        Dictionary<ArcGRBVar, double> pricingArcValues;
        public int PricingStatus { get; private set; }
        public double PricingObjective { get; private set; } = double.NaN;
        public int SupportStatus { get; private set; }
        public double SupportObjective { get; private set; } = double.NaN;
        public bool HasCandidate { get; private set; }
        public string CandidateRejectionReason { get; private set; }
        public SubProblemGeneratorPas(GRBModel myModel, Dictionary<IndividualType, Dictionary<IndividualID, double>> u_dic_A_theta,
            Dictionary<MasterConstrType, Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<SpaceTimeVertices, Dictionary<RouteID, double>>>>> u_Oth_dic,
            Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarDic_Type_ID_pas,
            Dictionary<IndividualID, List<ArcGRBVar>> VarDic_ID_veh,
            Dictionary<SpaceTimeVertices, Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>>> ArcGRBVarY_ID_ijtts,
            Dictionary<SpaceTimeVertices, Dictionary<IndividualType, List<ArcGRBVar>>> ArcGRBVarYListijtts,
            Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic,
            Dictionary<IndividualType, Dictionary<IndividualID, List<Arc>>> arcDicIndiTypeID,
            Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertex>>> DicFirstSpaceTimeVertex,
            Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertex>>> DicSecondSpaceTimeVertex,
            Dictionary<IndividualType, Dictionary<IndividualID, List<SpaceTimeVertices>>> DicSpaceTimeVertices,
            List<SpaceTimeVertices> ListSpaceTimeVertices,
            List<IndividualID> pasList, Dictionary<IndividualType, Dictionary<RouteID, List<Arc>>> DicTypeRID_Arc,
            Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, List<Arc>>>> arcDicIndiTypeIDArcType,
            int ID_sequence_pas, List<BB_info> pas_BB_info_subpro,
            List<BB_info> veh_BB_info_subpro = null)
        {
            this.myModel = myModel;
            this.u_dic_A_theta = u_dic_A_theta;
            this.u_Oth_dic = u_Oth_dic;
            this.VarDic_Type_ID_pas = VarDic_Type_ID_pas;
            this.VarDic_ID_veh = VarDic_ID_veh;
            this.ArcGRBVarY_ID_ijtts = ArcGRBVarY_ID_ijtts;
            this.ArcGRBVarYListijtts = ArcGRBVarYListijtts;
            this.DicFirstSpaceTimeVertex = DicFirstSpaceTimeVertex;
            this.DicSecondSpaceTimeVertex = DicSecondSpaceTimeVertex;
            this.DicSpaceTimeVertices = DicSpaceTimeVertices;
            this.ListSpaceTimeVertices = ListSpaceTimeVertices;
            this.arcDic = arcDic;
            this.arcDicIndiTypeID = arcDicIndiTypeID;
            this.pasList = pasList;
            this.arcDicIndiTypeIDArcType = arcDicIndiTypeIDArcType;
            this.ID_sequence_pas = ID_sequence_pas;
            individualTypeList = new List<IndividualType>();
            pasTypeList = new List<IndividualType>();
            pasUp = "pasUp";
            pasDown = "pasDown";
            veh = "veh";
            individualTypeList.Add(pasUp);
            individualTypeList.Add(pasDown);
            individualTypeList.Add(veh);
            pasTypeList.Add(pasUp);
            pasTypeList.Add(pasDown);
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
            pointTsO.individualID = "TsO"; pointTsO.individualID.O_or_D_or_M_none = "none";pointTsO.individualID.OutOrBack = "none";
            pointTsO.pointType = "TsO";
            pointTsD.individualID = "TsD";pointTsD.individualID.O_or_D_or_M_none = "none";pointTsD.individualID.OutOrBack = "none";
            pointVO.individualID = "VO"; pointVO.individualID.O_or_D_or_M_none = "none";pointVO.individualID.OutOrBack = "none";
            pointVO.pointType = "VO";
            pointVD.individualID = "VD"; pointVD.individualID.O_or_D_or_M_none = "none";pointVD.individualID.OutOrBack = "none";
            pointVD.pointType = "VD";
            pointTsD.pointType = "TsD"; pointO.individualID.individualType = "none"; pointD.individualID.individualType = "none"; pointVO.individualID.individualType = "none"; pointVD.individualID.individualType = "none"; pointTsO.individualID.individualType = "none"; pointTsD.individualID.individualType = "none";
            this.pas_BB_info_subpro = pas_BB_info_subpro;
            this.veh_BB_info_subpro = veh_BB_info_subpro ?? new List<BB_info>();
        }

        public void Generating_Sub_Problem_Var_Obj(out GRBModel myModel_dy_out)
        {
            myModel_dy_out = this.myModel;
            GRBLinExpr objective = new GRBLinExpr();
            // The retained master stores both product rows in >= form:
            // packageUse - W >= 0; W - packageUse - vehicleUse >= -1.
            // Thus c - A^T Pi contributes -Pi[first] + Pi[second] per package arc.
            foreach (var typeRoutes in VarDic_Type_ID_pas)
            {
                IndividualType type = typeRoutes.Key;
                if (type == veh) continue;
                foreach (var ownerRoute in typeRoutes.Value)
                {
                    IndividualID owner = ownerRoute.Key;
                    foreach (ArcGRBVar arcVar in ownerRoute.Value)
                    {
                        double coefficient = PackageArcReducedCost(type, owner, arcVar.arc, u_dic_A_theta, u_Oth_dic);
                        objective += coefficient * arcVar.GRBV;
                    }
                }
            }
            // The flow constraints select exactly one complete order. Its service
            // indicator is one; every unselected owner's arc is zero.
            myModel_dy_out.SetObjective(objective, GRB.MINIMIZE);
        }
        internal static double PackageArcReducedCost(IndividualType type, IndividualID owner, Arc arc,
            Dictionary<IndividualType, Dictionary<IndividualID, double>> coverageDuals,
            Dictionary<MasterConstrType, Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<SpaceTimeVertices, Dictionary<RouteID, double>>>>> rowDuals)
        {
            double coefficient = arc.value;
            bool coverageArc = type.ToString() == "pasUp"
                ? arc.SpaceTimeVertex1.spaceVertex.pointType.ToString() == "O"
                  && arc.SpaceTimeVertex2.spaceVertex.individualID.ToString() == "O" + owner
                : arc.SpaceTimeVertex2.spaceVertex.pointType.ToString() == "D"
                  && arc.SpaceTimeVertex1.spaceVertex.individualID.ToString() == "D" + owner;
            if (coverageArc) coefficient -= coverageDuals[type][owner];
            // Look up each family independently: a row may be absent from one family.
            var packageDuals = rowDuals[(MasterConstrType)"w_b_a_theta_q_0"];
            var combinedDuals = rowDuals[(MasterConstrType)"constr_sum_bq_dq_x_dl_w_1_constr"];
            var pair = arc.spaceTimeVertices;
            if (packageDuals.ContainsKey(type) && packageDuals[type].ContainsKey(owner)
                && packageDuals[type][owner].ContainsKey(pair))
                coefficient -= packageDuals[type][owner][pair].Values.Sum();
            if (combinedDuals.ContainsKey(type) && combinedDuals[type].ContainsKey(owner)
                && combinedDuals[type][owner].ContainsKey(pair))
                coefficient += combinedDuals[type][owner][pair].Values.Sum();
            return coefficient;
        }
        public GRBModel Generating_Sub_Constr(GRBModel myModel_dy_out, 
            out Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarDic_veh_pas)
        {
            // Jointly minimize over target orders, with one paired r+/r- path.
            var selectedOrders = new Dictionary<IndividualID, GRBVar>();
            GRBLinExpr selectedTotal = new GRBLinExpr();
            foreach (IndividualID owner in VarDic_Type_ID_pas[pasUp].Keys)
            {
                IndividualID pairedOwner = owner.ToString().Replace("Up", "Down");
                if (!VarDic_Type_ID_pas[pasDown].ContainsKey(pairedOwner))
                    throw new InvalidOperationException("Missing paired delivery fragment for " + owner);
                GRBVar selected = myModel_dy_out.AddVar(0, 1, 0, GRB.BINARY, "Selected_" + owner);
                selectedOrders.Add(owner, selected);
                selectedTotal += selected;
            }
            myModel_dy_out.AddConstr(selectedTotal, GRB.EQUAL, 1, "Select_one_complete_order");
            foreach (var typeRoutes in VarDic_Type_ID_pas)
            {
                IndividualType type = typeRoutes.Key;
                if (type != pasUp && type != pasDown) continue;
                Point startPoint = type == pasUp ? pointO : pointTsO;
                Point endPoint = type == pasUp ? pointTsD : pointD;
                foreach (var ownerRoute in typeRoutes.Value)
                {
                    IndividualID owner = ownerRoute.Key;
                    IndividualID parent = type == pasUp ? owner : (IndividualID)owner.ToString().Replace("Down", "Up");
                    if (!selectedOrders.ContainsKey(parent))
                        throw new InvalidOperationException("Missing paired pickup fragment for " + owner);
                    GRBVar selected = selectedOrders[parent];
                    GRBLinExpr sourceFlow = new GRBLinExpr();
                    GRBLinExpr sinkFlow = new GRBLinExpr();
                    var vertices = DicFirstSpaceTimeVertex[type][owner]
                        .Union(DicSecondSpaceTimeVertex[type][owner]);
                    foreach (SpaceTimeVertex vertex in vertices)
                    {
                        GRBLinExpr balance = new GRBLinExpr();
                        foreach (ArcGRBVar arcVar in ownerRoute.Value)
                        {
                            if (arcVar.arc.SpaceTimeVertex1.Equals(vertex)) balance += arcVar.GRBV;
                            if (arcVar.arc.SpaceTimeVertex2.Equals(vertex)) balance -= arcVar.GRBV;
                        }
                        if (vertex.spaceVertex.pointType == startPoint.pointType) sourceFlow += balance;
                        else if (vertex.spaceVertex.pointType == endPoint.pointType) sinkFlow += balance;
                        else myModel_dy_out.AddConstr(balance, GRB.EQUAL, 0,
                            "Package_balance_" + owner + "_" + vertex.spaceVertex.individualID + "_" + vertex.timeVertex);
                    }
                    myModel_dy_out.AddConstr(sourceFlow - selected, GRB.EQUAL, 0, "Package_source_" + owner);
                    myModel_dy_out.AddConstr(sinkFlow + selected, GRB.EQUAL, 0, "Package_sink_" + owner);
                    foreach (ArcGRBVar arcVar in ownerRoute.Value)
                        myModel_dy_out.AddConstr(arcVar.GRBV - selected, GRB.LESS_EQUAL, 0,
                            "Package_activation_" + arcVar.arc.arcVarName);
                }
            }
            //PasUp与PasDown的首尾相接约束
            Dictionary<IndividualID, Dictionary<ArcType, List<Arc>>> arcDicPasUpTypeIDTime = arcDicIndiTypeIDArcType[pasUp];
            Dictionary<IndividualID, Dictionary<ArcType, List<Arc>>> arcDicPasDownTypeIDTime = arcDicIndiTypeIDArcType[pasDown];

            Dictionary<IndividualID, List<SpaceTimeVertex>> DicIDFirstSTVpasUp = DicFirstSpaceTimeVertex[pasUp];
            Dictionary<IndividualID, List<SpaceTimeVertex>> DicIDSecondSTVpasDown = DicSecondSpaceTimeVertex[pasDown];

            foreach (var arcDicTypeIDTimeKV in arcDicPasUpTypeIDTime)
            {
                IndividualID individualIDUp = arcDicTypeIDTimeKV.Key;
                //选定individual
                List<ArcGRBVar> VarYListpasUpindividualID = VarDic_Type_ID_pas[pasUp][individualIDUp];
                //选定某个p对应的P+ varList
                List<Arc> arcListPasUpEndIDTime = arcDicTypeIDTimeKV.Value[typeEnd];
                //选定某个p对应的p+的所有end arc
                IndividualID individualIDDown = individualIDUp.ToString().Replace("Up", "Down");
                List<ArcGRBVar> VarYListpasDownindividualID = VarDic_Type_ID_pas[pasDown][individualIDDown];
                // 选定某个p对应的P- varList
                List<Arc> arcListPasDownStartIDTime = arcDicPasDownTypeIDTime[individualIDDown][typeStart];
                //选定某个p对应的p-的所有start arc

                //针对每个t，每个i都有一个

                List<SpaceTimeVertex> ListFirstSpaceTimeVertex = DicIDFirstSTVpasUp[individualIDUp];
                List<SpaceTimeVertex> ListSecondSpaceTimeVertex = DicIDSecondSTVpasDown[individualIDDown];
                List<SpaceTimeVertex> ListAllSpaceTimeVertex = ListFirstSpaceTimeVertex.Union(ListSecondSpaceTimeVertex).ToList<SpaceTimeVertex>();
                foreach (SpaceTimeVertex spaceTimeVertex in ListAllSpaceTimeVertex)
                {
                    GRBLinExpr constr5Flow = new GRBLinExpr();
                    GRBLinExpr constr5First = new GRBLinExpr();
                    GRBLinExpr constr5Second = new GRBLinExpr();
                    List<ArcGRBVar> ArcGRBVarYPasUpList = VarYListpasUpindividualID.Where(
                        t => t.arc.arcType.ToString() == typeEnd.ToString()
                        && t.arc.arcID.arcSpaceVertices[0].individualID.ToString() == spaceTimeVertex.spaceVertex.individualID.ToString()
                        && t.arc.timeVertices[1].ToString().Equals(spaceTimeVertex.timeVertex.ToString())
                        ).ToList();
                    List<ArcGRBVar> ArcGRBVarYPasDownList = VarYListpasDownindividualID.Where(
                        t => t.arc.arcType.ToString() == typeStart.ToString() &&
                        t.arc.arcID.arcSpaceVertices[1].individualID.ToString() == spaceTimeVertex.spaceVertex.individualID.ToString() &&
                        t.arc.timeVertices[0].ToString().Equals(spaceTimeVertex.timeVertex.ToString())).ToList();
                    if (ArcGRBVarYPasUpList.Count == 0 && ArcGRBVarYPasDownList.Count == 0) { continue; }
                    foreach (ArcGRBVar ArcGRBVarUp in ArcGRBVarYPasUpList)
                    {
                        constr5First += ArcGRBVarUp.GRBV;
                    }

                    foreach (ArcGRBVar ArcGRBVarDown in ArcGRBVarYPasDownList)
                    {
                        constr5Second += ArcGRBVarDown.GRBV;
                    }
                    constr5Flow = constr5First - constr5Second;
                    myModel_dy_out.AddConstr(constr5Flow, GRB.EQUAL, 0, "Constr5_Flow_" + individualIDUp.ToString() + "_j_" + spaceTimeVertex.spaceVertex.individualID.ToString() + "_t_" + spaceTimeVertex.timeVertex.ToString());
                }
            }

            VarDic_veh_pas = new Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>>();
            VarDic_veh_pas.Add(pasUp, VarDic_Type_ID_pas[pasUp]);
            VarDic_veh_pas.Add(pasDown, VarDic_Type_ID_pas[pasDown]);
            VarDic_veh_pas.Add(veh, VarDic_ID_veh);
            //生成新的字典
            //将原字典打开
            foreach (var branch in pas_BB_info_subpro)
            {
                if (branch.BB_zero_or_one != 0 && branch.BB_zero_or_one != 1)
                    throw new ArgumentException("A package branch value must be zero or one.");
                var domain = DicSpaceTimeVertices[branch.BB_indiType][branch.BB_indiID];
                if (branch.BB_type_ID_index < 0 || branch.BB_type_ID_index >= domain.Count)
                    throw new ArgumentException("Package branch space-time index is outside its domain.");
                SpaceTimeVertices pair = domain[branch.BB_type_ID_index];
                var ownerVars = VarDic_Type_ID_pas[branch.BB_indiType][branch.BB_indiID];
                GRBLinExpr branchUse = new GRBLinExpr();
                foreach (ArcGRBVar arcVar in ownerVars.Where(x => x.arc.spaceTimeVertices == pair))
                    branchUse += arcVar.GRBV;
                IndividualID parent = branch.BB_indiType == pasUp ? branch.BB_indiID
                    : (IndividualID)branch.BB_indiID.ToString().Replace("Down", "Up");
                if (branch.BB_zero_or_one == 1) branchUse -= selectedOrders[parent];
                myModel_dy_out.AddConstr(branchUse, GRB.EQUAL, 0,
                    "Package_branch_" + branch.BB_indiID + "_" + branch.BB_type_ID_index + "_" + branch.BB_zero_or_one);
            }
            return myModel_dy_out;
        }

        public void StartSubProOptimization_pas(
            out Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarDic_veh_pas)
        {
            Generating_Sub_Problem_Var_Obj(out GRBModel myModel_dy_out);
            myModel_dy_out = Generating_Sub_Constr(myModel_dy_out,out VarDic_veh_pas);
            myModel_dy_out.Optimize();
            PricingStatus = myModel_dy_out.Status;
            PricingObjective = myModel_dy_out.SolCount > 0 ? myModel_dy_out.ObjVal : double.NaN;
            SupportStatus = 0;
            SupportObjective = double.NaN;
            HasCandidate = false;
            CandidateRejectionReason = null;
            if (myModel_dy_out.SolCount == 0) return;
            pricingArcValues = new Dictionary<ArcGRBVar, double>();
            foreach (var typeRoutes in VarDic_Type_ID_pas)
                foreach (var ownerRoute in typeRoutes.Value)
                    foreach (ArcGRBVar arcVar in ownerRoute.Value)
                        pricingArcValues.Add(arcVar, arcVar.GRBV.X > 0.5 ? 1.0 : 0.0);

            foreach (var typeRoutes in VarDic_Type_ID_pas)
                foreach (var ownerRoute in typeRoutes.Value)
                {
                    var selected = ownerRoute.Value.Where(value => pricingArcValues[value] == 1)
                        .Select(value => value.arc).ToList();
                    if (selected.Count == 0) continue;
                    string reason;
                    if (!SubProblemGeneratorVeh.IsSingleSelectedPath(selected,
                        typeRoutes.Key == pasUp ? "O" : "TsO",
                        typeRoutes.Key == pasUp ? "TsD" : "D", out reason))
                    {
                        CandidateRejectionReason = ownerRoute.Key + ": " + reason;
                        return;
                    }
                }

            GeneratingVehRoutes(arcDic, VarDic_veh_pas, ArcGRBVarY_ID_ijtts, myModel_dy_out);
            myModel_dy_out.Optimize();
            SupportStatus = myModel_dy_out.Status;
            if (myModel_dy_out.SolCount > 0)
            {
                SupportObjective = myModel_dy_out.ObjVal;
                HasCandidate = true;
                foreach (var owner in VarDic_ID_veh)
                {
                    string reason;
                    if (!SubProblemGeneratorVeh.IsSingleSelectedPath(
                        owner.Value.Where(value => value.GRBV.X > 0.5).Select(value => value.arc),
                        "VO", "VD", out reason))
                    {
                        HasCandidate = false;
                        CandidateRejectionReason = "Support " + owner.Key + ": " + reason;
                        break;
                    }
                }
            }
        }

        public void Generating_Route_Y_pas_arc_ID_Dic(out Dictionary<RouteID, Dictionary<IndividualType, List<Arc>>> Route_Y_veh_arc_ID_Dic, 
            out Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarDic_Type_ID_pas,
            out int ID_sequence_pas_out)
        {
            StartSubProOptimization_pas(out VarDic_Type_ID_pas);
            Route_Y_veh_arc_ID_Dic = new Dictionary<RouteID, Dictionary<IndividualType, List<Arc>>>();
            Dictionary<IndividualType,List<Arc>> chosenArcDic = new Dictionary<IndividualType, List<Arc>>();
            ID_sequence_pas_out = ID_sequence_pas;
            if (!HasCandidate)
            {
                VarDic_Type_ID_pas = new Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>>();
                return;
            }
            ID_sequence_pas_out++;
            string whichPas = "";
            foreach (var typeIDListVar_KV in VarDic_Type_ID_pas)
            {
                List<Arc> chosenArcList = new List<Arc>();
                foreach (var IDListVar_KV in typeIDListVar_KV.Value)
                {
                    List<ArcGRBVar> arcGRBVarY_pas_List = IDListVar_KV.Value;
                    foreach (ArcGRBVar arcGRBVar in arcGRBVarY_pas_List)
                    {
                        if (arcGRBVar.GRBV.X > 0.5)
                        {
                            chosenArcList.Add(arcGRBVar.arc);
                            if (typeIDListVar_KV.Key!=veh)
                            {
                                whichPas = arcGRBVar.arc.individualID.ToString();
                            }
                        }
                    }
                }
                chosenArcDic.Add(typeIDListVar_KV.Key, chosenArcList);
            }
            RouteID routeID = "R_pas_No_" + ID_sequence_pas_out.ToString() + "_serving_" + whichPas;
            Console.WriteLine(routeID.ToString());
            Route_Y_veh_arc_ID_Dic.Add(routeID, chosenArcDic);
        }

        public void GeneratingVehRoutes(
        Dictionary<IndividualType, Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>>> arcDic,
        Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>> VarDic_veh_pas,
        Dictionary<SpaceTimeVertices, Dictionary<IndividualType, Dictionary<IndividualID, List<ArcGRBVar>>>> ArcGRBVarY_ID_ijtts,
        GRBModel myModel)
        {
            GRBLinExpr objLineExpr = new GRBLinExpr();
            foreach (var typeID_listArcVar in VarDic_veh_pas)
            {
                foreach (var ID_listArcVar in typeID_listArcVar.Value)
                {
                    IndividualID pasID = ID_listArcVar.Key;
                    foreach (ArcGRBVar Y_arcVar in ID_listArcVar.Value)
                    {
                        if (typeID_listArcVar.Key == veh)
                        {
                            objLineExpr+= Y_arcVar.GRBV* Y_arcVar.arc.value*999;
                        }
                        else
                        {
                            // Fix zeros as well as ones: support may not change the priced path.
                            myModel.AddConstr(Y_arcVar.GRBV, GRB.EQUAL, pricingArcValues[Y_arcVar],
                                "Fix_priced_" + Y_arcVar.arc.arcVarName);
                        }
                    }
                }
            }
            myModel.SetObjective(objLineExpr, GRB.MINIMIZE);

            foreach (var STV_type_ID_ListVar in ArcGRBVarY_ID_ijtts)
            {
                SpaceTimeVertices STV = STV_type_ID_ListVar.Key;
                foreach (var type_ID_ListVar_KV in STV_type_ID_ListVar.Value)
                {
                    if (type_ID_ListVar_KV.Key == veh)
                    {
                        continue;
                    }
                    foreach (var ID_ListVar_KV in type_ID_ListVar_KV.Value)
                    {
                        IndividualID pasID = ID_ListVar_KV.Key;
                        IndividualID visvehID = "visveh" + pasID.ToString();
                        foreach (ArcGRBVar packageArc in ID_ListVar_KV.Value)
                        {
                            if (pricingArcValues[packageArc] == 0) continue;
                            string tailType = packageArc.arc.SpaceTimeVertex1.spaceVertex.pointType.ToString();
                            string headType = packageArc.arc.SpaceTimeVertex2.spaceVertex.pointType.ToString();
                            if (tailType == "O" || tailType == "TsO" || headType == "D" || headType == "TsD")
                                continue; // Artificial package source/sink connectors have no carrier arc.
                            List<ArcGRBVar> vehicleArcs;
                            ArcGRBVar supportArc = null;
                            if (STV_type_ID_ListVar.Value[veh].TryGetValue(visvehID, out vehicleArcs))
                                supportArc = vehicleArcs.Find(x => packageArc.arc.arcType == typeOper
                                    ? x.arc.arcType == typeOper : x.arc.arcType != typeOper);
                            if (supportArc == null)
                            {
                                myModel.AddConstr(new GRBLinExpr(), GRB.EQUAL, 1,
                                    "Missing_support_" + packageArc.arc.arcVarName);
                                continue;
                            }
                            myModel.AddConstr(supportArc.GRBV, GRB.EQUAL, 1,
                                "Support_" + packageArc.arc.arcVarName);
                        }
                    }
                }
            }

            foreach (var IndiTypeIDTime_KV in arcDic)
            {
                Dictionary<IndividualID, Dictionary<ArcType, Dictionary<ArcID, Dictionary<ArcTime, Arc>>>> arcDicIndiTypeIDTime = IndiTypeIDTime_KV.Value;
                IndividualType individualType = IndiTypeIDTime_KV.Key;
                if (individualType != veh)
                {
                    continue;
                }
                Dictionary<IndividualID, List<SpaceTimeVertex>> DicIDFirstSTV = DicFirstSpaceTimeVertex[individualType];
                Dictionary<IndividualID, List<SpaceTimeVertex>> DicIDSecondSTV = DicSecondSpaceTimeVertex[individualType];
                Point startPoint = new Point();
                Point endPoint = new Point();
                if (individualType == pasUp)// Select the pickup-side source and sink.
                {
                    startPoint = pointO;
                    endPoint = pointTsD;
                }
                else if (individualType == pasDown)
                {
                    startPoint = pointTsO;
                    endPoint = pointD;
                }
                else if (individualType == veh)
                {
                    startPoint = pointVO;
                    endPoint = pointVD;
                }
                Dictionary<IndividualID, List<ArcGRBVar>> DicIDVarY = VarDic_veh_pas[individualType];
                foreach (var IDVarY_KV in DicIDVarY)
                {
                    IndividualID individualID = IDVarY_KV.Key;
                    List<ArcGRBVar> ArcGRBVarList = IDVarY_KV.Value;
                    List<ArcGRBVar> processedArcGRBVarList = new List<ArcGRBVar>();
                    List<SpaceTimeVertex> ListFirstSpaceTimeVertex = DicIDFirstSTV[individualID];
                    List<SpaceTimeVertex> ListSecondSpaceTimeVertex = DicIDSecondSTV[individualID];
                    List<SpaceTimeVertex> ListAllSpaceTimeVertex = ListFirstSpaceTimeVertex.Union(ListSecondSpaceTimeVertex).ToList<SpaceTimeVertex>();
                    GRBLinExpr constr1FirstY_start = new GRBLinExpr();
                    GRBLinExpr constr1SecondY_start = new GRBLinExpr();
                    GRBLinExpr constr1FirstYSecondY_start = new GRBLinExpr();
                    GRBLinExpr constr1Z_start = new GRBLinExpr();
                    GRBLinExpr constr1FirstY_end = new GRBLinExpr();
                    GRBLinExpr constr1SecondY_end = new GRBLinExpr();
                    GRBLinExpr constr1FirstYSecondY_end = new GRBLinExpr();
                    GRBLinExpr constr1Z_end = new GRBLinExpr();
                    foreach (SpaceTimeVertex spaceTimeVertex1 in ListAllSpaceTimeVertex)
                    {
                        //选定i,t
                        // TODO: Check source/sink waiting arcs for delayed departure.
                        Point point_I = spaceTimeVertex1.spaceVertex;
                        int arcTimeVertex_T = spaceTimeVertex1.timeVertex;
                        GRBLinExpr constr1FirstY = new GRBLinExpr();
                        GRBLinExpr constr1SecondY = new GRBLinExpr();
                        foreach (ArcGRBVar arcGRBVar2 in ArcGRBVarList)
                        {
                            Arc arc2 = arcGRBVar2.arc;
                            Point point_J_0 = arc2.spaceVertices[0];
                            if (point_J_0.individualID == point_I.individualID &&
                                arc2.timeVertices[0] == arcTimeVertex_T)
                            {
                                constr1FirstY += arcGRBVar2.GRBV;
                            }
                            Point point_J_1 = arc2.spaceVertices[1];
                            if (point_J_1.individualID == point_I.individualID &&
                                arc2.timeVertices[1] == arcTimeVertex_T)
                            {
                                constr1SecondY += arcGRBVar2.GRBV;
                            }
                        }
                        GRBLinExpr constr1FirstYSecondY = constr1FirstY - constr1SecondY;
                        if (point_I.pointType == startPoint.pointType)
                        {
                            constr1FirstY_start += constr1FirstY;
                            constr1SecondY_start += constr1SecondY;
                        }
                        else if (point_I.pointType == endPoint.pointType)
                        {
                            constr1FirstY_end += constr1FirstY;
                            constr1SecondY_end += constr1SecondY;
                        }
                        else
                        {
                            myModel.AddConstr(constr1FirstYSecondY, GRB.EQUAL, 0, "Constr1_flow_balance_IndiID_" + individualID.ToString() + "_" + point_I.individualID.ToString() + "_" + arcTimeVertex_T.ToString());
                        }
                    }
                    if (individualID.ToString().Contains("pas"))
                    {
                        //初始解强制有解
                        constr1Z_start += 1;
                        constr1Z_end += 1;
                    }
                    else if (individualID.ToString().Contains("veh"))
                    {
                        //强制出车，不出的话就直接out and back
                        constr1Z_start += 1;
                        constr1Z_end += 1;
                    }
                    constr1FirstYSecondY_start = constr1FirstY_start - constr1SecondY_start;
                    constr1FirstYSecondY_end = constr1FirstY_end - constr1SecondY_end;
                    myModel.AddConstr(constr1FirstYSecondY_start - constr1Z_start, GRB.EQUAL, 0, "Constr1_flow_out_IndiID_" + individualID.ToString() + "_" + startPoint.individualID.ToString());
                    myModel.AddConstr(constr1FirstYSecondY_end + constr1Z_end, GRB.EQUAL, 0, "Constr1_flow_back_IndiID_" + individualID.ToString() + "_" + endPoint.individualID.ToString());
                }
            }
            SubProblemGeneratorVeh.ApplyVehicleBranches(myModel, VarDic_ID_veh,
                DicSpaceTimeVertices, veh_BB_info_subpro);
        }
    }
}
