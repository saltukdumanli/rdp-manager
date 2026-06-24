using RdpManager.Core.Entities;
using RdpManager.Core.Models;

namespace RdpManager.Core.Interfaces;

public interface IFreeRdpCommandBuilder
{
    FreeRdpCommand Build(Connection connection, string executablePath);
}
