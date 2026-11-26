using EngramaCoreStandar.Results;

using OficinaIA.Share.DtoModels.TestModule;
using OficinaIA.Share.Objects.TestModule;

namespace OficinaIA.API.EngramaLevels.Domain.Interfaces
{
	public interface ITestDomain
	{
		Task<Response<IEnumerable<Test_Table>>> GetTestTableDataType(DtoGetTestTableDataType PostModel);
		Task<Response<Test_Table>> SaveTest_Table(DtoaveTest_Table PostModel);
		Task<Response<IEnumerable<Test_Table>>> TestTable(DtoTestTable DAOmodel);
	}
}
