
using OficinaIA.API.EngramaLevels.Infrastructure.Entity;

namespace OficinaIA.API.EngramaLevels.Infrastructure.Interfaces
{
	public interface ITestRepository
	{
		Task<IEnumerable<spGetTestTable.Result>> spGetTestTable(spGetTestTable.Request DAOmodel);
		Task<IEnumerable<spGetTestTableDataType.Result>> spGetTestTableDataType(spGetTestTableDataType.Request PostModel);
		Task<spSaveTest_Table.Result> spSaveTest_Table(spSaveTest_Table.Request PostModel);
	}
}
